using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.Core.Game.Pathfinding;

public sealed class FlowFieldCache(
	GameMap map,
	OccupancyGrid occupancy,
	Func<int, int, PassageMask, SpatialLayer, int, bool, int> cost)
{
	private const int MaxFields = 32;

	private readonly Dictionary<(long Goal, PassageMask Mask, SpatialLayer Layer, int Radius, bool Collision, int Version), FlowField> _fields = [];
	private readonly LinkedList<FlowField> _order = new();
	private readonly List<(long Goal, PassageMask Mask, SpatialLayer Layer, int Radius, bool Collision, int Version)> _staleKeys = [];

	public FlowField GetOrCreate(
		long goalTile,
		PassageMask mask,
		SpatialLayer collisionLayer,
		int radius = 0,
		bool enableCollision = true)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(radius);
		if (!enableCollision) radius = 0;
		var version = occupancy.Version;
		CleanStale(version);

		var key = (goalTile, mask, collisionLayer, radius, enableCollision, version);

		if (_fields.TryGetValue(key, out var field))
		{
			_order.Remove(field);
			_order.AddFirst(field);
			return field;
		}

		field = new FlowField(map, goalTile, mask, (x, y, passage) => cost(x, y, passage, collisionLayer, radius, enableCollision));
		_fields.Add(key, field);
		_order.AddFirst(field);

		if (_fields.Count <= MaxFields) return field;
		var oldest = _order.Last?.Value;
		_order.RemoveLast();

		if (oldest is null) return field;

		_staleKeys.Clear();
		foreach (var pair in _fields)
		{
			if (ReferenceEquals(pair.Value, oldest)) _staleKeys.Add(pair.Key);
		}
		foreach (var staleKey in _staleKeys) _fields.Remove(staleKey);

		return field;
	}

	public FlowField GetOrCreate(long goalTile, PassageMask mask, int radius = 0, bool enableCollision = true)
		=> GetOrCreate(goalTile, mask, SpatialLayers.DefaultFromPassage(mask), radius, enableCollision);

	private void CleanStale(int version)
	{
		if (_fields.Count == 0) return;

		_staleKeys.Clear();
		foreach (var key in _fields.Keys)
		{
			if (key.Version != version) _staleKeys.Add(key);
		}
		foreach (var key in _staleKeys)
		{
			var field = _fields[key];
			_fields.Remove(key);
			_order.Remove(field);
		}
	}
}
