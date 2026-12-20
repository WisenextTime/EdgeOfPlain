using System;
using System.Collections.Generic;
using System.Threading;
using Arch.Core;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Snapshots;

namespace EdgeOfPlain.Core.Game.Components;

/// <summary>
/// Session-scoped registry of ECS component types and snapshot codecs.
/// Prevents snapshots from resolving components registered by unrelated sessions and
/// avoids holding mod component <see cref="Type"/> instances in a process-wide codec cache.
/// </summary>
public sealed class ComponentCatalog
{
	private readonly Lock _gate = new();
	private readonly Dictionary<Type, Entry> _byType = [];
	private readonly Dictionary<string, Entry> _bySignature = new(StringComparer.Ordinal);
	private bool _sealed;

	public bool IsSealed
	{
		get
		{
			lock (_gate) return _sealed;
		}
	}

	public ComponentType Register<T>() where T : unmanaged
	{
		var type = typeof(T);
		lock (_gate)
		{
			if (_byType.TryGetValue(type, out var existing))
				return existing.ComponentType;

			ThrowIfSealedLocked();
			var componentType = EntityBlueprintBuilder.RegisterComponent<T>();
			AddLocked(type, componentType);
			return componentType;
		}
	}

	internal void RegisterRuntimeType(Type type, ComponentType componentType)
	{
		ArgumentNullException.ThrowIfNull(type);
		lock (_gate)
		{
			if (_byType.ContainsKey(type)) return;
			ThrowIfSealedLocked();
			AddLocked(type, componentType);
		}
	}

	internal ComponentSnapshotCodec GetOrCreateCodecForCapture(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);
		lock (_gate)
		{
			if (_byType.TryGetValue(type, out var existing))
				return existing.Codec;

			var codec = ComponentSnapshotCodec.Create(type);
			if (!_sealed && ComponentRegistry.TypeToComponentType.TryGetValue(type, out var componentType))
			{
				var signature = ComponentSnapshotCodec.Signature(type);
				if (!_bySignature.ContainsKey(signature))
				{
					var entry = new Entry(type, componentType, codec, signature);
					_byType[type] = entry;
					_bySignature[signature] = entry;
				}
			}

			return codec;
		}
	}

	internal bool TryGetBySignature(
		string signature,
		out Type type,
		out ComponentType componentType,
		out ComponentSnapshotCodec codec)
	{
		lock (_gate)
		{
			if (_bySignature.TryGetValue(signature, out var entry))
			{
				type = entry.Type;
				componentType = entry.ComponentType;
				codec = entry.Codec;
				return true;
			}
		}

		type = null!;
		componentType = default;
		codec = null!;
		return false;
	}

	public void Seal()
	{
		lock (_gate) _sealed = true;
	}

	private void AddLocked(Type type, ComponentType componentType)
	{
		var signature = ComponentSnapshotCodec.Signature(type);
		if (_bySignature.TryGetValue(signature, out var existing) && existing.Type != type)
			throw new InvalidOperationException(
				$"Component signature '{signature}' is already registered in this session to '{existing.Type}'.");

		var codec = ComponentSnapshotCodec.Create(type);
		var entry = new Entry(type, componentType, codec, signature);
		_byType[type] = entry;
		_bySignature[signature] = entry;
	}

	private void ThrowIfSealedLocked()
	{
		if (_sealed) throw new InvalidOperationException("Component catalog is already sealed.");
	}

	private sealed record Entry(Type Type, ComponentType ComponentType, ComponentSnapshotCodec Codec, string Signature);
}
