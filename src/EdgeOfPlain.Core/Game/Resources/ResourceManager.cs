using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Resources;

public sealed class ResourceManager
{
	private readonly PlayerTable _players;
	private readonly List<PendingGlobalChange> _pending = [];

	public ResourceManager(PlayerTable players)
	{
		ArgumentNullException.ThrowIfNull(players);
		_players = players;
	}

	public bool HasPendingChanges => _pending.Count != 0;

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

	public void Add(int playerId, ResourceDef resource, Fixed64 delta)
	{
		ValidatePlayerId(playerId);
		ArgumentNullException.ThrowIfNull(resource);
		RequireGlobal(resource);
		EnsureGlobalResource(playerId, resource.Id);
		_pending.Add(new PendingGlobalChange(playerId, resource.Id, delta, resource.CanBeNegative, false));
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
		EnsureGlobalResource(playerId, resource.Id);
		_pending.Add(new PendingGlobalChange(playerId, resource.Id, amount, resource.CanBeNegative, true));
	}

	public int Settle()
	{
		if (_pending.Count == 0) return 0;

		var applied = 0;
		foreach (var change in _pending)
		{
			var player = _players.GetOrCreate(change.PlayerId);
			player.EnsureGlobalResource(change.ResourceId);
			var value = change.Set
				? change.Amount
				: player.GetGlobalResource(change.ResourceId) + change.Amount;
			if (!change.CanBeNegative && value < Fixed64.Zero) value = Fixed64.Zero;
			player.SetGlobalResource(change.ResourceId, value);
			applied++;
		}

		_pending.Clear();
		return applied;
	}

	internal bool EnsureGlobalResource(int playerId, string resourceId)
	{
		ValidatePlayerId(playerId);
		return _players.GetOrCreate(playerId).EnsureGlobalResource(resourceId);
	}

	internal void EnqueueGlobalChange(int playerId, string resourceId, Fixed64 delta, bool canBeNegative, bool set)
	{
		ValidatePlayerId(playerId);
		_pending.Add(new PendingGlobalChange(playerId, resourceId, delta, canBeNegative, set));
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

	private readonly record struct PendingGlobalChange(int PlayerId, string ResourceId, Fixed64 Amount,
		bool CanBeNegative, bool Set);
}
