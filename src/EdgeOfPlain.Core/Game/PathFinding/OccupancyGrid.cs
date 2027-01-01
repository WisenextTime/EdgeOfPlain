using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Pathfinding;

public sealed class OccupancyGrid
{
	private readonly Dictionary<long, List<EntityHandle>> _buildingsByTile = [];
	private readonly Dictionary<long, SpatialLayer> _layerMaskByTile = [];
	private readonly Dictionary<EntityHandle, List<long>> _tilesByBuilding = [];
	private readonly Dictionary<EntityHandle, SpatialLayer> _layersByBuilding = [];

	public int Version { get; private set; }
	internal IReadOnlyDictionary<EntityHandle, List<long>> Buildings => _tilesByBuilding;

	internal SpatialLayer GetBuildingLayers(EntityHandle building)
		=> _layersByBuilding.GetValueOrDefault(building, SpatialLayer.None);

	internal void Restore(IReadOnlyDictionary<EntityHandle, long[]> buildings, int version)
	{
		var layered = new Dictionary<EntityHandle, (SpatialLayer Layers, long[] Tiles)>(buildings.Count);
		foreach (var (building, tiles) in buildings)
			layered.Add(building, (SpatialLayer.Ground, tiles));
		Restore(layered, version);
	}

	internal void Restore(IReadOnlyDictionary<EntityHandle, (SpatialLayer Layers, long[] Tiles)> buildings, int version)
	{
		_buildingsByTile.Clear();
		_layerMaskByTile.Clear();
		_tilesByBuilding.Clear();
		_layersByBuilding.Clear();

		foreach (var (building, (layers, tiles)) in buildings)
		{
			if (layers == SpatialLayer.None) continue;

			_tilesByBuilding.Add(building, [.. tiles]);
			_layersByBuilding.Add(building, layers);

			foreach (var tile in tiles)
			{
				if (!_buildingsByTile.TryGetValue(tile, out var occupants))
					_buildingsByTile.Add(tile, occupants = []);
				if (!occupants.Contains(building)) occupants.Add(building);

				_layerMaskByTile[tile] = _layerMaskByTile.GetValueOrDefault(tile, SpatialLayer.None) | layers;
			}
		}

		Version = version;
	}

	public bool IsOccupied(int tileX, int tileY, SpatialLayer layer = SpatialLayer.All)
		=> layer != SpatialLayer.None &&
		   _layerMaskByTile.TryGetValue(Key(tileX, tileY), out var mask) &&
		   (mask & layer) != SpatialLayer.None;

	public SpatialLayer GetOccupiedLayers(int tileX, int tileY)
		=> _layerMaskByTile.GetValueOrDefault(Key(tileX, tileY), SpatialLayer.None);

	public void Add(
		EntityHandle building,
		Footprint footprint,
		int tileX,
		int tileY,
		GameMap map,
		SpatialLayer layers = SpatialLayer.Ground)
	{
		if (layers == SpatialLayer.None) return;

		var tiles = _tilesByBuilding.TryGetValue(building, out var existing) ? existing : [];
		var existingLayers = _layersByBuilding.GetValueOrDefault(building, SpatialLayer.None);
		var combinedLayers = existingLayers | layers;
		var changed = combinedLayers != existingLayers;

		if (changed)
		{
			_layersByBuilding[building] = combinedLayers;
			for (var i = 0; i < tiles.Count; i++)
			{
				var tile = tiles[i];
				_layerMaskByTile[tile] = _layerMaskByTile.GetValueOrDefault(tile, SpatialLayer.None) | combinedLayers;
			}
		}

		for (var y = tileY - footprint.Up; y <= tileY + footprint.Down; y++)
		{
			if (y < 0 || y >= map.Height) continue;

			for (var x = tileX - footprint.Left; x <= tileX + footprint.Right; x++)
			{
				if (x < 0 || x >= map.Width) continue;

				changed |= AddTile(building, Key(x, y), tiles, combinedLayers);
			}
		}

		if (!changed) return;

		_tilesByBuilding[building] = tiles;
		_layersByBuilding[building] = combinedLayers;
		Version++;
	}

	public void Add(
		EntityHandle building,
		Footprint footprint,
		Vector2d position,
		int radius,
		GameMap map,
		SpatialLayer layers = SpatialLayer.Ground)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(radius);
		if (layers == SpatialLayer.None) return;

		var tile = map.WorldToTile(position);
		Add(building, footprint, tile.X, tile.Y, map, layers);
		if (radius == 0) return;

		var combinedLayers = _layersByBuilding[building];
		var reach = ((long)radius + GameMap.TileSize - 1) / GameMap.TileSize + 1;
		var minX = (int)Math.Max(0, tile.X - reach);
		var minY = (int)Math.Max(0, tile.Y - reach);
		var maxX = (int)Math.Min(map.Width - 1L, tile.X + reach);
		var maxY = (int)Math.Min(map.Height - 1L, tile.Y + reach);
		var tiles = _tilesByBuilding.TryGetValue(building, out var existing) ? existing : [];
		var changed = false;
		for (var y = minY; y <= maxY; y++)
		for (var x = minX; x <= maxX; x++)
		{
			var dx = FixedMath.Max(Fixed64.Zero, FixedMath.Max((Fixed64)x * GameMap.TileSize - position.X,
				position.X - (Fixed64)(x + 1) * GameMap.TileSize)) / (Fixed64)radius;
			var dy = FixedMath.Max(Fixed64.Zero, FixedMath.Max((Fixed64)y * GameMap.TileSize - position.Y,
				position.Y - (Fixed64)(y + 1) * GameMap.TileSize)) / (Fixed64)radius;
			if (dx >= Fixed64.One || dy >= Fixed64.One || dx * dx + dy * dy >= Fixed64.One) continue;
			changed |= AddTile(building, Key(x, y), tiles, combinedLayers);
		}

		if (!changed) return;
		_tilesByBuilding[building] = tiles;
		Version++;
	}

	private bool AddTile(EntityHandle building, long tile, List<long> tiles, SpatialLayer layers)
	{
		if (!_buildingsByTile.TryGetValue(tile, out var buildings))
			_buildingsByTile.Add(tile, buildings = []);

		var previousMask = _layerMaskByTile.GetValueOrDefault(tile, SpatialLayer.None);
		var nextMask = previousMask | layers;
		var added = false;

		if (!buildings.Contains(building))
		{
			buildings.Add(building);
			tiles.Add(tile);
			added = true;
		}

		if (nextMask != previousMask)
		{
			_layerMaskByTile[tile] = nextMask;
			added = true;
		}

		return added;
	}

	public void Remove(EntityHandle building)
	{
		if (!_tilesByBuilding.Remove(building, out var tiles)) return;
		_layersByBuilding.Remove(building);

		foreach (var key in tiles)
		{
			var buildings = _buildingsByTile[key];
			buildings.Remove(building);

			if (buildings.Count == 0)
			{
				_buildingsByTile.Remove(key);
				_layerMaskByTile.Remove(key);
			}
			else
			{
				var mask = SpatialLayer.None;
				for (var i = 0; i < buildings.Count; i++)
					mask |= _layersByBuilding.GetValueOrDefault(buildings[i], SpatialLayer.None);

				if (mask == SpatialLayer.None)
					_layerMaskByTile.Remove(key);
				else
					_layerMaskByTile[key] = mask;
			}
		}

		Version++;
	}

	private static long Key(int x, int y) => (uint)x | (long)y << 32;
}
