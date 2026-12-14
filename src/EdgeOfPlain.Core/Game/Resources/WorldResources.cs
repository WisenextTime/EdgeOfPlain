using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arch.Core;
using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Resources;

public sealed class WorldResources
{
	private static readonly Dictionary<World, WorldResources> _byWorld = [];

	private readonly ResourceManager _manager;
	private readonly Dictionary<int, SortedDictionary<string, Fixed64>> _players = [];
	private readonly List<PendingLocalChange> _pending = [];

	private WorldResources(ResourceManager manager)
	{
		_manager = manager;
	}

	public bool HasPendingChanges => _pending.Count != 0;

	public static WorldResources Create(World world, ResourceManager manager)
	{
		ArgumentNullException.ThrowIfNull(manager);
		var resources = new WorldResources(manager);
		_byWorld[world] = resources;
		return resources;
	}

	public static WorldResources? TryGet(World world) => _byWorld.GetValueOrDefault(world);

	public static WorldResources Get(World world) =>
		_byWorld.TryGetValue(world, out var resources)
			? resources
			: throw new InvalidOperationException("World resources are not registered for this world.");

	public static void Dispose(World world) => _byWorld.Remove(world);

	public Fixed64 Get(int playerId, ResourceDef resource)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		EnsureGlobalBucket(playerId, resource);
		return TryGetLocalAmount(playerId, resource.Id, out var amount) ? amount : Fixed64.Zero;
	}

	public bool TryGet(int playerId, ResourceDef resource, out Fixed64 amount)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		EnsureGlobalBucket(playerId, resource);
		return TryGetLocalAmount(playerId, resource.Id, out amount);
	}

	public void Add(int playerId, ResourceDef resource, Fixed64 delta)
	{
		ValidatePlayerId(playerId);
		ValidateLocalResource(resource);
		EnsureGlobalBucket(playerId, resource);
		_pending.Add(new PendingLocalChange(playerId, resource, delta, false));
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
		EnsureGlobalBucket(playerId, resource);
		_pending.Add(new PendingLocalChange(playerId, resource, amount, true));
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

		var applied = 0;
		foreach (var change in _pending)
		{
			var resource = change.Resource;
			_manager.EnsureGlobalResource(change.PlayerId, resource.Id);

			var current = TryGetLocalAmount(change.PlayerId, resource.Id, out var stored) ? stored : Fixed64.Zero;
			var value = change.Set ? change.Amount : current + change.Amount;
			if (!resource.CanBeNegative && value < Fixed64.Zero) value = Fixed64.Zero;

			if (resource.UnitHoldLimit > Fixed64.Zero && value > resource.UnitHoldLimit)
			{
				var overflow = value - resource.UnitHoldLimit;
				value = resource.UnitHoldLimit;
				if (overflow > Fixed64.Zero)
					_manager.EnqueueGlobalChange(change.PlayerId, resource.Id, overflow, resource.CanBeNegative, false);
			}

			SetLocalAmount(change.PlayerId, resource.Id, value);
			applied++;
		}

		_pending.Clear();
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

	internal void Restore(IEnumerable<(int PlayerId, string ResourceId, long RawAmount)> entries)
	{
		_players.Clear();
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

	private void EnsureGlobalBucket(int playerId, ResourceDef resource)
	{
		_manager.EnsureGlobalResource(playerId, resource.Id);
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

	private readonly record struct PendingLocalChange(int PlayerId, ResourceDef Resource, Fixed64 Amount, bool Set);
}
