using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Resources;

public sealed class ResourceManager
{
	private readonly PlayerTable _players;
	private List<PendingGlobalChange> _pending = [];
	private List<PendingGlobalChange> _settling = [];

	public ResourceManager(PlayerTable players)
	{
		ArgumentNullException.ThrowIfNull(players);
		_players = players;
	}

	public bool HasPendingChanges => _pending.Count != 0;

	internal PlayerTable Players => _players;

	public Fixed64 Get(int playerId, ResourceDef resource)
	{
		ArgumentNullException.ThrowIfNull(resource);
		ValidatePlayerId(playerId);
		RequireGlobal(resource);
		return _players.Get(playerId)?.GetGlobalResource(resource.Id) ?? Fixed64.Zero;
	}

	public bool TryGet(int playerId, ResourceDef resource, out Fixed64 amount)
	{
		ArgumentNullException.ThrowIfNull(resource);
		ValidatePlayerId(playerId);
		RequireGlobal(resource);
		var player = _players.Get(playerId);
		if (player is not null) return player.TryGetGlobalResource(resource.Id, out amount);
		amount = Fixed64.Zero;
		return false;
	}

	public bool EnsureGlobalResource(int playerId, ResourceDef resource)
	{
		ValidatePlayerId(playerId);
		ArgumentNullException.ThrowIfNull(resource);
		if (!resource.IsGlobal)
			throw new InvalidOperationException(
				$"Resource '{resource.Id}' is not global; use the per-world resource API instead.");
		return EnsureGlobalResource(playerId, resource.Id);
	}

	public Fixed64 GetStorageLimit(int playerId, ResourceDef resource)
	{
		ValidatePlayerId(playerId);
		ArgumentNullException.ThrowIfNull(resource);
		RequireGlobal(resource);
		var player = _players.Get(playerId);
		return player is not null && player.TryGetGlobalStorageLimit(resource.Id, out var limit)
			? limit
			: resource.StorageLimit;
	}

	public bool TryGetStorageLimit(int playerId, ResourceDef resource, out Fixed64 limit)
	{
		ValidatePlayerId(playerId);
		ArgumentNullException.ThrowIfNull(resource);
		RequireGlobal(resource);
		var player = _players.Get(playerId);
		if (player is not null && player.TryGetGlobalStorageLimit(resource.Id, out limit)) return true;
		limit = resource.StorageLimit;
		return false;
	}

	public void SetStorageLimit(int playerId, ResourceDef resource, Fixed64 limit)
	{
		ValidatePlayerId(playerId);
		ArgumentNullException.ThrowIfNull(resource);
		RequireGlobal(resource);
		if (limit < ResourceDef.UnlimitedStorageLimit)
			throw new ArgumentOutOfRangeException(nameof(limit), limit,
				"Storage limit must be non-negative or -1 for unlimited.");
		_pending.Add(new PendingGlobalChange(playerId, resource, limit, false, PendingKind.StorageLimit));
	}

	public void AddStorageLimit(int playerId, ResourceDef resource, Fixed64 delta)
	{
		ValidatePlayerId(playerId);
		ArgumentNullException.ThrowIfNull(resource);
		RequireGlobal(resource);
		_pending.Add(new PendingGlobalChange(playerId, resource, delta, false, PendingKind.AddStorageLimit));
	}

	public void Add(int playerId, ResourceDef resource, Fixed64 delta)
	{
		ValidatePlayerId(playerId);
		ArgumentNullException.ThrowIfNull(resource);
		RequireGlobal(resource);
		_pending.Add(new PendingGlobalChange(playerId, resource, delta, resource.CanBeNegative, PendingKind.Add));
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
		ArgumentNullException.ThrowIfNull(resource);
		RequireGlobal(resource);
		_pending.Add(new PendingGlobalChange(playerId, resource, amount, resource.CanBeNegative, PendingKind.Set));
	}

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
				var player = _players.GetOrCreate(change.PlayerId);
				var resourceId = change.Resource.Id;

				if (change.Kind is PendingKind.StorageLimit or PendingKind.AddStorageLimit)
				{
					ApplyStorageLimitChange(player, change);
					applied++;
					continue;
				}

				player.EnsureGlobalResource(resourceId);
				var value = change.Kind == PendingKind.Set
					? change.Value
					: player.GetGlobalResource(resourceId) + change.Value;
				if (!change.CanBeNegative && value < Fixed64.Zero) value = Fixed64.Zero;

				var limit = player.TryGetGlobalStorageLimit(resourceId, out var storageLimit)
					? storageLimit
					: change.Resource.StorageLimit;
				if (limit >= Fixed64.Zero && value > limit) value = limit;

				player.SetGlobalResource(resourceId, value);
				applied++;
			}
		}
		finally
		{
			_settling.Clear();
		}

		return applied;
	}

	private static void ApplyStorageLimitChange(PlayerData player, PendingGlobalChange change)
	{
		var resourceId = change.Resource.Id;
		var storageLimit = change.Value;

		if (change.Kind == PendingKind.AddStorageLimit)
		{
			var current = player.TryGetGlobalStorageLimit(resourceId, out var storedLimit)
				? storedLimit
				: change.Resource.StorageLimit;
			storageLimit = StorageLimits.Offset(current, change.Value);
		}

		player.SetGlobalStorageLimit(resourceId, storageLimit);
		if (storageLimit >= Fixed64.Zero &&
		    player.TryGetGlobalResource(resourceId, out var stored) && stored > storageLimit)
			player.SetGlobalResource(resourceId, storageLimit);
	}

	internal bool EnsureGlobalResource(int playerId, string resourceId)
	{
		ValidatePlayerId(playerId);
		return _players.GetOrCreate(playerId).EnsureGlobalResource(resourceId);
	}

	internal void ClearPending() => _pending.Clear();

	private static void RequireGlobal(ResourceDef resource)
	{
		if (!resource.IsGlobal)
			throw new InvalidOperationException(
				$"Resource '{resource.Id}' is not global; use the per-world resource API instead.");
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

	private readonly record struct PendingGlobalChange(int PlayerId, ResourceDef Resource, Fixed64 Value,
		bool CanBeNegative, PendingKind Kind);
}
