using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Locomotion;

public sealed record CompiledLocomotionMode(
	string Id,
	PassageMask Passage,
	SpatialLayer Layer,
	Fixed64 TargetAltitude,
	Fixed64 AltitudeRate,
	Fixed64 MaxVelocity,
	Fixed64 Acceleration,
	Fixed64 RotationalVelocity,
	bool AlignBeforeTurn,
	bool CanMove,
	bool RequiresClearTile,
	bool AutoTrackSurfaceLayer);

public sealed class LocomotionProfile
{
	private readonly Dictionary<string, byte> _indexById;

	internal LocomotionProfile(int id, string key, CompiledLocomotionMode[] modes, byte initialModeIndex)
	{
		Id = id;
		Key = key;
		Modes = modes;
		InitialModeIndex = initialModeIndex;
		_indexById = new Dictionary<string, byte>(modes.Length, StringComparer.Ordinal);
		for (var i = 0; i < modes.Length; i++)
			_indexById[modes[i].Id] = (byte)i;
	}

	public int Id { get; }
	public string Key { get; }
	public CompiledLocomotionMode[] Modes { get; }
	public byte InitialModeIndex { get; }

	public bool TryGetModeIndex(string modeId, out byte index)
		=> _indexById.TryGetValue(modeId, out index);
}

public sealed class LocomotionCatalog
{
	public const int NoneId = 0;
	public const int MaxModesPerProfile = 255;

	private readonly Lock _gate = new();
	private readonly List<LocomotionProfile> _byId = [];
	private readonly Dictionary<string, int> _idByKey = new(StringComparer.Ordinal);

	public int Count
	{
		get
		{
			lock (_gate) return _byId.Count;
		}
	}

	public int Register(string key, EntityDef entityDef, MovementTrait traitDef)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(entityDef);
		ArgumentNullException.ThrowIfNull(traitDef);

		lock (_gate)
		{
			if (_idByKey.TryGetValue(key, out var existingId))
				return existingId;

			var profile = Compile(key, _byId.Count + 1, entityDef, traitDef);
			_byId.Add(profile);
			_idByKey.Add(key, profile.Id);
			return profile.Id;
		}
	}

	public LocomotionProfile Get(int id)
	{
		if (TryGet(id, out var profile)) return profile;
		throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown locomotion profile id.");
	}

	public bool TryGet(int id, [NotNullWhen(true)] out LocomotionProfile? profile)
	{
		lock (_gate)
		{
			var index = id - 1;
			if ((uint)index < (uint)_byId.Count)
			{
				profile = _byId[index];
				return true;
			}

			profile = null;
			return false;
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			_byId.Clear();
			_idByKey.Clear();
		}
	}

	private static LocomotionProfile Compile(string key, int id, EntityDef entityDef, MovementTrait traitDef)
	{
		if (traitDef.Modes.Count == 0)
		{
			var layer = traitDef.DefaultLayer ?? SpatialLayers.DefaultFromPassage(traitDef.Passage);
			if (!SpatialLayers.IsSingleLayer(layer))
				throw new InvalidOperationException(
					$"Entity '{key}' movementTrait DefaultLayer ({layer}) must be a single spatial layer.");

			var singleMode = new CompiledLocomotionMode(
				"default",
				traitDef.Passage,
				layer,
				DefaultAltitude(layer),
				Fixed64.Zero,
				traitDef.MaxVelocity,
				traitDef.Acceleration,
				traitDef.RotationalVelocity,
				traitDef.AlignBeforeTurn,
				CanMove: true,
				RequiresClearTile: true,
				AutoTrackSurfaceLayer: traitDef.AutoTrackSurfaceLayer);

			return new LocomotionProfile(id, key, [singleMode], initialModeIndex: 0);
		}

		if (traitDef.Modes.Count > MaxModesPerProfile)
			throw new InvalidOperationException(
				$"Entity '{key}' defines {traitDef.Modes.Count} locomotion modes (max {MaxModesPerProfile}).");

		var modes = new CompiledLocomotionMode[traitDef.Modes.Count];
		var seenIds = new HashSet<string>(StringComparer.Ordinal);
		byte initialIndex = 0;
		var foundInitial = string.IsNullOrWhiteSpace(traitDef.InitialMode);

		for (var i = 0; i < traitDef.Modes.Count; i++)
		{
			var mode = traitDef.Modes[i];
			if (string.IsNullOrWhiteSpace(mode.Id))
				throw new InvalidOperationException(
					$"Entity '{key}' locomotion mode at index {i} has an empty id.");
			if (!seenIds.Add(mode.Id))
				throw new InvalidOperationException(
					$"Entity '{key}' defines duplicate locomotion mode id '{mode.Id}'.");
			if (!SpatialLayers.IsSingleLayer(mode.Layer))
				throw new InvalidOperationException(
					$"Entity '{key}' locomotion mode '{mode.Id}' Layer ({mode.Layer}) must be a single spatial layer.");
			if (mode.AltitudeRate < Fixed64.Zero)
				throw new InvalidOperationException(
					$"Entity '{key}' locomotion mode '{mode.Id}' AltitudeRate cannot be negative.");

			modes[i] = new CompiledLocomotionMode(
				mode.Id,
				mode.Passage,
				mode.Layer,
				mode.TargetAltitude ?? DefaultAltitude(mode.Layer),
				mode.AltitudeRate,
				mode.MaxVelocity ?? traitDef.MaxVelocity,
				mode.Acceleration ?? traitDef.Acceleration,
				mode.RotationalVelocity ?? traitDef.RotationalVelocity,
				mode.AlignBeforeTurn ?? traitDef.AlignBeforeTurn,
				mode.CanMove,
				mode.RequiresClearTile,
				mode.AutoTrackSurfaceLayer);

			if (!foundInitial && string.Equals(mode.Id, traitDef.InitialMode, StringComparison.Ordinal))
			{
				initialIndex = (byte)i;
				foundInitial = true;
			}
		}

		if (!foundInitial)
			throw new InvalidOperationException(
				$"Entity '{key}' InitialMode '{traitDef.InitialMode}' does not match any locomotion mode.");

		return new LocomotionProfile(id, key, modes, initialIndex);
	}

	private static Fixed64 DefaultAltitude(SpatialLayer layer) => layer switch
	{
		SpatialLayer.Air => Fixed64.One,
		SpatialLayer.Underwater => -Fixed64.One,
		_ => Fixed64.Zero,
	};
}
