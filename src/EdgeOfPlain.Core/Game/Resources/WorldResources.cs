using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Resources;

public sealed class WorldResources : IWorldSnapshotParticipant
{
	public const string SnapshotSectionId = "core:resources";

	private readonly ResourceManager _manager;
	private readonly Dictionary<int, SortedDictionary<string, Fixed64>> _players = [];
	private readonly Dictionary<int, SortedDictionary<string, Fixed64>> _storageLimits = [];
	private List<PendingLocalChange> _pending = [];
	private List<PendingLocalChange> _settling = [];

	internal WorldResources(ResourceManager manager)
	{
		_manager = manager ?? throw new ArgumentNullException(nameof(manager));
	}

	public string SectionId => SnapshotSectionId;

	public bool HasPendingChanges => _pending.Count != 0;

	public void WriteSnapshot(WorldSnapshotWriter snapshotWriter, GameWorld world)
	{
		var writer = snapshotWriter.Writer;
		var resources = ExportResources();
		writer.Write(resources.Count);
		foreach (var (playerId, resourceId, amount) in resources)
		{
			writer.Write(playerId);
			writer.Write(resourceId);
			writer.Write(amount.m_rawValue);
		}

		var storageLimits = ExportStorageLimits();
		writer.Write(storageLimits.Count);
		foreach (var (playerId, resourceId, limit) in storageLimits)
		{
			writer.Write(playerId);
			writer.Write(resourceId);
			writer.Write(limit.m_rawValue);
		}
	}

	public void ReadSnapshot(WorldSnapshotReader snapshotReader, GameWorld world)
	{
		var reader = snapshotReader.Reader;
		var resourceCount = snapshotReader.ReadCount(sizeof(int) + 1 + sizeof(long));
		var resources = new (int PlayerId, string ResourceId, long Amount)[resourceCount];
		for (var i = 0; i < resourceCount; i++)
		{
			resources[i] = (reader.ReadInt32(), reader.ReadString(), reader.ReadInt64());
		}

		var storageLimitCount = snapshotReader.ReadCount(sizeof(int) + 1 + sizeof(long));
		var storageLimits = new (int PlayerId, string ResourceId, long Limit)[storageLimitCount];
		for (var i = 0; i < storageLimitCount; i++)
		{
			storageLimits[i] = (reader.ReadInt32(), reader.ReadString(), reader.ReadInt64());
		}

		Restore(resources);
		RestoreStorageLimits(storageLimits);
	}

	public Fixed64 Get(int playerId, ResourceDef resource)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		return TryGetLocalAmount(playerId, resource.Id, out var amount) ? amount : Fixed64.Zero;
	}

	public bool TryGet(int playerId, ResourceDef resource, out Fixed64 amount)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		return TryGetLocalAmount(playerId, resource.Id, out amount);
	}

	public Fixed64 GetStorageLimit(int playerId, ResourceDef resource)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		return TryGetStorageLimit(playerId, resource.Id, out var limit) ? limit : resource.StorageLimit;
	}

	public bool TryGetStorageLimit(int playerId, ResourceDef resource, out Fixed64 limit)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		if (TryGetStorageLimit(playerId, resource.Id, out limit)) return true;
		limit = resource.StorageLimit;
		return false;
	}

	public void SetStorageLimit(int playerId, ResourceDef resource, Fixed64 limit)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		if (limit < ResourceDef.UnlimitedStorageLimit)
			throw new ArgumentOutOfRangeException(nameof(limit), limit,
				"Storage limit must be non-negative or -1 for unlimited.");
		_pending.Add(new PendingLocalChange(playerId, resource, limit, PendingKind.StorageLimit));
	}

	public void AddStorageLimit(int playerId, ResourceDef resource, Fixed64 delta)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		_pending.Add(new PendingLocalChange(playerId, resource, delta, PendingKind.AddStorageLimit));
	}

	public void Add(int playerId, ResourceDef resource, Fixed64 delta)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		_pending.Add(new PendingLocalChange(playerId, resource, delta, PendingKind.Add));
	}

	public void Remove(int playerId, ResourceDef resource, Fixed64 amount)
	{
		if (amount < Fixed64.Zero)
			throw new ArgumentOutOfRangeException(nameof(amount), amount, "Removal amount must be non-negative.");
		Add(playerId, resource, Fixed64.Zero - amount);
	}

	public void Set(int playerId, ResourceDef resource, Fixed64 amount)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		_pending.Add(new PendingLocalChange(playerId, resource, amount, PendingKind.Set));
	}

	public Fixed64 GetGlobal(int playerId, ResourceDef resource) => _manager.Get(playerId, resource);

	public bool TryGetGlobal(int playerId, ResourceDef resource, out Fixed64 amount) =>
		_manager.TryGet(playerId, resource, out amount);

	public bool EnsureGlobalResource(int playerId, ResourceDef resource) =>
		_manager.EnsureGlobalResource(playerId, resource);

	public void AddGlobal(int playerId, ResourceDef resource, Fixed64 delta) =>
		_manager.Add(playerId, resource, delta);

	public void RemoveGlobal(int playerId, ResourceDef resource, Fixed64 amount) =>
		_manager.Remove(playerId, resource, amount);

	public void SetGlobal(int playerId, ResourceDef resource, Fixed64 amount) =>
		_manager.Set(playerId, resource, amount);
	public int Settle()
	{
		if (_pending.Count == 0) return 0;

		(_pending, _settling) = (_settling, _pending);

		var applied = 0;
		try
		{
			for (var i = 0; i < _settling.Count; i++)
			{
				var change = _settling[i];
				var resource = change.Resource;

				if (change.Kind is PendingKind.StorageLimit or PendingKind.AddStorageLimit)
				{
					ApplyStorageLimitChange(change, resource);
					applied++;
					continue;
				}

				var current = TryGetLocalAmount(change.PlayerId, resource.Id, out var stored) ? stored : Fixed64.Zero;
				var value = change.Kind == PendingKind.Set ? change.Value : current + change.Value;
				if (!resource.CanBeNegative && value < Fixed64.Zero) value = Fixed64.Zero;

				var limit = TryGetStorageLimit(change.PlayerId, resource.Id, out var storedLimit)
					? storedLimit
					: resource.StorageLimit;
				if (limit >= Fixed64.Zero && value > limit) value = limit;

				SetLocalAmount(change.PlayerId, resource.Id, value);
				applied++;
			}
		}
		finally
		{
			_settling.Clear();
		}

		return applied;
	}

	internal IReadOnlyList<(int PlayerId, string ResourceId, Fixed64 Amount)> ExportResources()
	{
		var result = new List<(int, string, Fixed64)>();
		foreach (var player in _players.OrderBy(pair => pair.Key))
		{
			foreach (var resource in player.Value)
				result.Add((player.Key, resource.Key, resource.Value));
		}

		return result;
	}

	internal IReadOnlyList<(int PlayerId, string ResourceId, Fixed64 Limit)> ExportStorageLimits()
	{
		var result = new List<(int, string, Fixed64)>();
		foreach (var player in _storageLimits.OrderBy(pair => pair.Key))
		{
			foreach (var limit in player.Value)
				result.Add((player.Key, limit.Key, limit.Value));
		}

		return result;
	}

	internal void RestoreStorageLimits(IEnumerable<(int PlayerId, string ResourceId, long RawLimit)> entries)
	{
		_storageLimits.Clear();
		_pending.Clear();
		var seen = new HashSet<(int, string)>();
		foreach (var (playerId, resourceId, rawLimit) in entries)
		{
			if (playerId < PlayerTable.Neutral || string.IsNullOrWhiteSpace(resourceId) ||
			    !seen.Add((playerId, resourceId)))
				throw new InvalidDataException("Invalid world storage limit state.");
			var limit = Fixed64.FromRaw(rawLimit);
			if (limit < ResourceDef.UnlimitedStorageLimit)
				throw new InvalidDataException("Invalid world storage limit state.");
			if (!_storageLimits.TryGetValue(playerId, out var limits))
			{
				limits = new SortedDictionary<string, Fixed64>(StringComparer.Ordinal);
				_storageLimits.Add(playerId, limits);
			}
			limits.Add(resourceId, limit);
		}
	}

	internal void Restore(IEnumerable<(int PlayerId, string ResourceId, long RawAmount)> entries)
	{
		_players.Clear();
		_storageLimits.Clear();
		_pending.Clear();
		var seen = new HashSet<(int, string)>();
		foreach (var (playerId, resourceId, rawAmount) in entries)
		{
			if (playerId < PlayerTable.Neutral || string.IsNullOrWhiteSpace(resourceId) ||
			    !seen.Add((playerId, resourceId)))
				throw new InvalidDataException("Invalid world resource state.");
			if (!_players.TryGetValue(playerId, out var resources))
			{
				resources = new SortedDictionary<string, Fixed64>(StringComparer.Ordinal);
				_players.Add(playerId, resources);
			}
			resources.Add(resourceId, Fixed64.FromRaw(rawAmount));
		}
	}

	private void ApplyStorageLimitChange(PendingLocalChange change, ResourceDef resource)
	{
		var storageLimit = change.Value;

		if (change.Kind == PendingKind.AddStorageLimit)
		{
			var current = TryGetStorageLimit(change.PlayerId, resource.Id, out var storedLimit)
				? storedLimit
				: resource.StorageLimit;
			storageLimit = StorageLimits.Offset(current, change.Value);
		}

		SetStorageLimitValue(change.PlayerId, resource.Id, storageLimit);
		ClampLocalAmount(change.PlayerId, resource, storageLimit);
	}

	private bool TryGetStorageLimit(int playerId, string resourceId, out Fixed64 limit)
	{
		if (_storageLimits.TryGetValue(playerId, out var limits) && limits.TryGetValue(resourceId, out limit)) return true;
		limit = Fixed64.Zero;
		return false;
	}

	private void SetStorageLimitValue(int playerId, string resourceId, Fixed64 limit)
	{
		if (!_storageLimits.TryGetValue(playerId, out var limits))
		{
			limits = new SortedDictionary<string, Fixed64>(StringComparer.Ordinal);
			_storageLimits.Add(playerId, limits);
		}

		limits[resourceId] = limit;
	}

	private void ClampLocalAmount(int playerId, ResourceDef resource, Fixed64 limit)
	{
		if (limit < Fixed64.Zero) return;
		if (!TryGetLocalAmount(playerId, resource.Id, out var amount) || amount <= limit) return;
		SetLocalAmount(playerId, resource.Id, limit);
	}

	private bool TryGetLocalAmount(int playerId, string resourceId, out Fixed64 amount)
	{
		if (_players.TryGetValue(playerId, out var resources) && resources.TryGetValue(resourceId, out amount)) return true;
		amount = Fixed64.Zero;
		return false;
	}

	private void SetLocalAmount(int playerId, string resourceId, Fixed64 amount)
	{
		if (amount == Fixed64.Zero)
		{
			if (!_players.TryGetValue(playerId, out var existing)) return;
			existing.Remove(resourceId);
			if (existing.Count == 0) _players.Remove(playerId);
			return;
		}

		if (!_players.TryGetValue(playerId, out var resources))
		{
			resources = new SortedDictionary<string, Fixed64>(StringComparer.Ordinal);
			_players.Add(playerId, resources);
		}

		resources[resourceId] = amount;
	}

	private static void ValidateLocalResource(ResourceDef resource)
	{
		ArgumentNullException.ThrowIfNull(resource);
		if (resource.IsGlobal)
			throw new InvalidOperationException(
				$"Resource '{resource.Id}' is global; use the player/global resource API instead.");
	}

	private static void ValidatePlayerId(int playerId)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(playerId, PlayerTable.Neutral);
	}

	private enum PendingKind
	{
		Add,
		Set,
		StorageLimit,
		AddStorageLimit,
	}

	private readonly record struct PendingLocalChange(int PlayerId, ResourceDef Resource, Fixed64 Value, PendingKind Kind);
}
