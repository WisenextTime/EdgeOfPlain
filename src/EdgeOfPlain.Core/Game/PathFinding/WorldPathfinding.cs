using System;
using System.Collections.Generic;
using System.IO;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Pathfinding;

public sealed class WorldPathfinding : IWorldSnapshotParticipant
{
	public const string SnapshotSectionId = "core:pathfinding";

	private static readonly Fixed64 _tileSize = (Fixed64)GameMap.TileSize;
	private static readonly Fixed64 _pointEpsilon = (Fixed64)0.01;
	private static readonly Fixed64 _overlapTolerance = (Fixed64)0.01;
	private static readonly Fixed64 _cornerPushBias = (Fixed64)0.002;
	private const int MaxSubSteps = 16;
	private const int MaxDepenetratePasses = 4;

	private readonly Dictionary<EntityHandle, EntityPath> _paths = [];

	public WorldPathfinding(GameMap map)
	{
		Map = map ?? throw new ArgumentNullException(nameof(map));
		Occupancy = new OccupancyGrid();
		Fields = new FlowFieldCache(map, Occupancy, Cost);
	}

	public string SectionId => SnapshotSectionId;

	public GameMap Map { get; }
	public OccupancyGrid Occupancy { get; }
	public FlowFieldCache Fields { get; }

	public IReadOnlyDictionary<EntityHandle, EntityPath> Paths => _paths;

	public void WriteSnapshot(WorldSnapshotWriter snapshotWriter, GameWorld world)
	{
		var writer = snapshotWriter.Writer;
		writer.Write(Occupancy.Version);

		var orderedPaths = new List<(int Index, EntityPath Path)>(_paths.Count);
		foreach (var (handle, path) in _paths)
			orderedPaths.Add((snapshotWriter.GetEntityIndex(handle), path));
		orderedPaths.Sort(static (left, right) => left.Index.CompareTo(right.Index));

		writer.Write(orderedPaths.Count);
		foreach (var (entityIndex, path) in orderedPaths)
		{
			writer.Write(entityIndex);
			writer.Write(path.TargetTile);
			writer.Write(path.Index);
			writer.Write(path.RepathAttempts);
			writer.Write(path.StuckFrames);
			writer.Write(path.BestGoalDistance.m_rawValue);
			writer.Write(path.Waypoints.Count);
			foreach (var point in path.Waypoints)
			{
				writer.Write(point.X.m_rawValue);
				writer.Write(point.Y.m_rawValue);
			}
		}

		var orderedBuildings = new List<(int Index, SpatialLayer Layers, IReadOnlyCollection<long> Tiles)>(Occupancy.Buildings.Count);
		foreach (var (handle, tiles) in Occupancy.Buildings)
			orderedBuildings.Add((snapshotWriter.GetEntityIndex(handle), Occupancy.GetBuildingLayers(handle), tiles));
		orderedBuildings.Sort(static (left, right) => left.Index.CompareTo(right.Index));

		writer.Write(orderedBuildings.Count);
		foreach (var (entityIndex, layers, tiles) in orderedBuildings)
		{
			writer.Write(entityIndex);
			writer.Write((byte)layers);
			writer.Write(tiles.Count);
			foreach (var tile in tiles) writer.Write(tile);
		}
	}

	public void ReadSnapshot(WorldSnapshotReader snapshotReader, GameWorld world)
	{
		var reader = snapshotReader.Reader;
		var occupancyVersion = reader.ReadInt32();

		_paths.Clear();
		var pathCount = snapshotReader.ReadCount(5 * sizeof(int) + 2 * sizeof(long));
		for (var i = 0; i < pathCount; i++)
		{
			var handle = snapshotReader.GetEntityHandle(reader.ReadInt32());
			var target = reader.ReadInt64();
			var index = reader.ReadInt32();
			var attempts = reader.ReadInt32();
			var stuckFrames = reader.ReadInt32();
			var bestGoalDistance = Fixed64.FromRaw(reader.ReadInt64());
			var pointCount = snapshotReader.ReadCount(2 * sizeof(long));
			var points = new List<Vector2d>(pointCount);
			for (var k = 0; k < pointCount; k++)
				points.Add(new Vector2d(Fixed64.FromRaw(reader.ReadInt64()), Fixed64.FromRaw(reader.ReadInt64())));

			if (index < 0 || index > pointCount || attempts < 0 || stuckFrames < 0)
				throw new InvalidDataException("Invalid path state.");
			if (_paths.ContainsKey(handle))
				throw new InvalidDataException("Duplicate entity path.");

			var restored = new EntityPath(points, target)
			{
				Index = index,
				RepathAttempts = attempts,
				StuckFrames = stuckFrames,
				BestGoalDistance = bestGoalDistance,
			};
			_paths.Add(handle, restored);
		}

		var occupied = new Dictionary<EntityHandle, (SpatialLayer Layers, long[] Tiles)>();
		var buildingCount = snapshotReader.ReadCount(2 * sizeof(int) + sizeof(byte));
		for (var i = 0; i < buildingCount; i++)
		{
			var handle = snapshotReader.GetEntityHandle(reader.ReadInt32());
			var layers = (SpatialLayer)reader.ReadByte();
			if ((layers & ~SpatialLayer.All) != SpatialLayer.None)
				throw new InvalidDataException("Invalid occupancy layer mask.");
			var tileCount = snapshotReader.ReadCount(sizeof(long));
			var tiles = new long[tileCount];
			for (var k = 0; k < tileCount; k++) tiles[k] = reader.ReadInt64();
			if (!occupied.TryAdd(handle, (layers, tiles)))
				throw new InvalidDataException("Duplicate occupied entity.");
		}

		Occupancy.Restore(occupied, occupancyVersion);
	}

	public void ComputePath(EntityHandle handle)
	{
		if (!HasPath(handle)) return;

		var (x, y) = FlowField.Unpack(_paths[handle].TargetTile);
		ComputePath(handle, (x, y), false);
	}

	public void ComputePath(EntityHandle handle, (int X, int Y) goalTile, bool fresh)
	{
		var entity = handle.Value;
		if (!entity.IsAlive()) return;

		if (!entity.TryGet<NavigationMaskComponent>(out var nav) || !nav.CanMove || nav.ActivePassage == PassageMask.None)
		{
			ClearPath(handle);
			return;
		}

		var collisionLayer = entity.TryGet<SpatialLayerComponent>(out var layer)
			? layer.CollisionLayer
			: SpatialLayer.Ground;
		var hasCollision = entity.TryGet<CollisionComponent>(out var collision) && collision.EnableCollision;
		var radius = hasCollision ? Math.Max(0, collision.Radius) : 0;
		var clamped = ClampGoal(goalTile, nav.ActivePassage, collisionLayer, radius, hasCollision);
		if (Cost(clamped.X, clamped.Y, nav.ActivePassage, collisionLayer, radius, hasCollision) <= 0)
		{
			ClearPath(handle);
			return;
		}
		var packed = FlowField.Pack(clamped.X, clamped.Y);
		var field = Fields.GetOrCreate(packed, nav.ActivePassage, collisionLayer, radius, hasCollision);

		var position = entity.Get<TransformComponent>().Position;
		var tile = Map.WorldToTile(position);
		var waypoints = BuildPath(field, position, tile.X, tile.Y, nav.ActivePassage, collisionLayer, hasCollision);

		if (fresh || !HasPath(handle))
			SetPath(handle, waypoints, packed);
		else
			Repath(handle, waypoints);
	}

	private List<Vector2d> BuildPath(
		FlowField field,
		Vector2d startPosition,
		int startX,
		int startY,
		PassageMask mask,
		SpatialLayer collisionLayer,
		bool enableCollision)
	{
		var waypoints = new List<Vector2d>();
		var (x, y) = (startX, startY);
		var (goalX, goalY) = FlowField.Unpack(field.GoalTile);

		if (!(x == goalX && y == goalY) && field.Next(x, y) is null)
		{
			var bestDistSq = Fixed64.MaxValue;
			var bestFieldDist = Fixed64.MaxValue;
			(int X, int Y)? fallback = null;

			for (var dy = -1; dy <= 1; dy++)
			for (var dx = -1; dx <= 1; dx++)
			{
				if (dx == 0 && dy == 0) continue;

				var nx = x + dx;
				var ny = y + dy;
				var fieldDist = field.Distance(nx, ny);
				if (fieldDist >= Fixed64.MaxValue) continue;
				if (!IsTilePassable(nx, ny, mask, collisionLayer, enableCollision)) continue;
				if (dx != 0 && dy != 0 &&
				    (!IsTilePassable(x + dx, y, mask, collisionLayer, enableCollision) ||
				     !IsTilePassable(x, y + dy, mask, collisionLayer, enableCollision)))
					continue;

				var center = Map.TileCenter(nx, ny);
				var distSq = startPosition.DistanceSquared(center);
				if (distSq < bestDistSq || distSq == bestDistSq && fieldDist < bestFieldDist)
				{
					bestDistSq = distSq;
					bestFieldDist = fieldDist;
					fallback = (nx, ny);
				}
			}

			if (fallback is null) return waypoints;

			(x, y) = fallback.Value;
			waypoints.Add(Map.TileCenter(x, y));
		}

		while (!(x == goalX && y == goalY))
		{
			var next = field.Next(x, y);
			if (next is null) break;

			(x, y) = next.Value;
			waypoints.Add(Map.TileCenter(x, y));
		}

		return CompressPath(waypoints);
	}

	private static List<Vector2d> CompressPath(List<Vector2d> waypoints)
	{
		var result = new List<Vector2d>(waypoints.Count);

		foreach (var waypoint in waypoints)
		{
			if (result.Count < 2)
			{
				result.Add(waypoint);
				continue;
			}

			var previous = result[^2];
			var current = result[^1];
			var directionA = current - previous;
			var directionB = waypoint - current;

			if (Vector2d.Dot(directionA, directionB) > (Fixed64)0.999 * directionA.Magnitude * directionB.Magnitude)
				result.RemoveAt(result.Count - 1);

			result.Add(waypoint);
		}

		return result;
	}

	public bool HasPath(EntityHandle entity) => _paths.ContainsKey(entity);

	public void SetPath(EntityHandle entity, List<Vector2d> waypoints, long targetTile)
		=> _paths[entity] = new EntityPath(waypoints, targetTile);

	public void Repath(EntityHandle entity, List<Vector2d> waypoints)
	{
		if (!_paths.TryGetValue(entity, out var path)) return;

		path.Waypoints.Clear();
		path.Waypoints.AddRange(waypoints);
		path.Index = 0;
		path.StuckFrames = 0;
		path.BestGoalDistance = Fixed64.MaxValue;
	}

	public void ClearPath(EntityHandle entity) => _paths.Remove(entity);

	public int Count => _paths.Count;

	public bool CanPlace(int tileX, int tileY, Footprint construction, PassageMask placementMask, SpatialLayer occupiedLayers)
	{
		if (placementMask == PassageMask.None) return false;

		for (var y = tileY - construction.Up; y <= tileY + construction.Down; y++)
		for (var x = tileX - construction.Left; x <= tileX + construction.Right; x++)
		{
			if (!Map.IsInside(x, y)) return false;
			if ((Map.GetTerrainPassage(x, y) & placementMask) == PassageMask.None) return false;
			if (Occupancy.IsOccupied(x, y, occupiedLayers)) return false;
		}

		return true;
	}

	public (int X, int Y) ClampGoal((int X, int Y) goal, PassageMask mask, int collisionRadius = 0, bool enableCollision = true)
		=> ClampGoal(goal, mask, SpatialLayers.DefaultFromPassage(mask), collisionRadius, enableCollision);

	public (int X, int Y) ClampGoal(
		(int X, int Y) goal,
		PassageMask mask,
		SpatialLayer collisionLayer,
		int collisionRadius = 0,
		bool enableCollision = true)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(collisionRadius);
		if (Cost(goal.X, goal.Y, mask, collisionLayer, collisionRadius, enableCollision) > 0) return goal;

		for (var radius = 1; radius <= Map.Width + Map.Height; radius++)
		{
			for (var dx = -radius; dx <= radius; dx++)
			{
				var x = goal.X + dx;
				if ((uint)x >= (uint)Map.Width) continue;

				var dy = radius - Math.Abs(dx);

				var yPlus = goal.Y + dy;
				if ((uint)yPlus < (uint)Map.Height && Cost(x, yPlus, mask, collisionLayer, collisionRadius, enableCollision) > 0)
					return (x, yPlus);

				if (dy != 0)
				{
					var yMinus = goal.Y - dy;
					if ((uint)yMinus < (uint)Map.Height && Cost(x, yMinus, mask, collisionLayer, collisionRadius, enableCollision) > 0)
						return (x, yMinus);
				}
			}
		}

		return goal;
	}

	public int Cost(int tileX, int tileY, PassageMask mask)
		=> Cost(tileX, tileY, mask, SpatialLayers.DefaultFromPassage(mask), 0, true);

	public int Cost(int tileX, int tileY, PassageMask mask, int radius, bool enableCollision)
		=> Cost(tileX, tileY, mask, SpatialLayers.DefaultFromPassage(mask), radius, enableCollision);

	public int Cost(int tileX, int tileY, PassageMask mask, SpatialLayer collisionLayer, int radius, bool enableCollision)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(radius);
		var centerCost = PointCost(tileX, tileY, mask, collisionLayer, enableCollision);
		if (centerCost == 0 || !enableCollision || radius == 0) return centerCost;
		var centerX = (long)tileX * GameMap.TileSize + GameMap.TileSize / 2;
		var centerY = (long)tileY * GameMap.TileSize + GameMap.TileSize / 2;
		if (centerX < radius || centerY < radius || centerX + radius > (long)Map.Width * GameMap.TileSize ||
		    centerY + radius > (long)Map.Height * GameMap.TileSize) return 0;

		var minX = (int)((centerX - radius) / GameMap.TileSize);
		var minY = (int)((centerY - radius) / GameMap.TileSize);
		var maxX = (int)Math.Min(Map.Width - 1L, (centerX + radius) / GameMap.TileSize);
		var maxY = (int)Math.Min(Map.Height - 1L, (centerY + radius) / GameMap.TileSize);
		var squaredRadius = (long)radius * radius;
		for (var y = minY; y <= maxY; y++)
		for (var x = minX; x <= maxX; x++)
		{
			var dx = Math.Max(0, Math.Max((long)x * GameMap.TileSize - centerX, centerX - ((long)x + 1) * GameMap.TileSize));
			var dy = Math.Max(0, Math.Max((long)y * GameMap.TileSize - centerY, centerY - ((long)y + 1) * GameMap.TileSize));
			if (dx * dx + dy * dy >= squaredRadius) continue;
			if (PointCost(x, y, mask, collisionLayer, true) == 0) return 0;
		}
		return centerCost;
	}

	private int PointCost(int tileX, int tileY, PassageMask mask, SpatialLayer collisionLayer, bool enableCollision)
	{
		if (enableCollision && collisionLayer != SpatialLayer.None && Occupancy.IsOccupied(tileX, tileY, collisionLayer))
			return 0;

		var best = 0;

		for (var bit = 1; bit <= (int)PassageMask.Cliff; bit <<= 1)
		{
			if ((mask & (PassageMask)bit) == 0) continue;

			var cost = Map.GetMoveCost(tileX, tileY, (PassageMask)bit);

			if (cost > 0)
				best = best == 0 ? cost : Math.Min(best, cost);
		}

		return best;
	}

	public bool IsTilePassable(int tileX, int tileY, PassageMask mask, bool enableCollision = true)
		=> IsTilePassable(tileX, tileY, mask, SpatialLayers.DefaultFromPassage(mask), enableCollision);

	public bool IsTilePassable(int tileX, int tileY, PassageMask mask, SpatialLayer collisionLayer, bool enableCollision = true)
		=> Map.IsInside(tileX, tileY) && PointCost(tileX, tileY, mask, collisionLayer, enableCollision) > 0;

	public bool OverlapsBlockedTile(Vector2d position, PassageMask mask, int radius, bool enableCollision = true)
		=> OverlapsBlockedTile(position, mask, SpatialLayers.DefaultFromPassage(mask), radius, enableCollision);

	public bool OverlapsBlockedTile(
		Vector2d position,
		PassageMask mask,
		SpatialLayer collisionLayer,
		int radius,
		bool enableCollision = true)
	{
		var effectiveRadius = enableCollision ? Math.Max(0, radius) : 0;
		var mapWidth = (Fixed64)(Map.Width * GameMap.TileSize);
		var mapHeight = (Fixed64)(Map.Height * GameMap.TileSize);

		if (effectiveRadius == 0)
		{
			if (position.X < Fixed64.Zero || position.Y < Fixed64.Zero ||
			    position.X >= mapWidth || position.Y >= mapHeight)
				return true;

			var tile = Map.WorldToTile(position);
			return !IsTilePassable(tile.X, tile.Y, mask, collisionLayer, enableCollision);
		}

		var r = (Fixed64)effectiveRadius;
		if (position.X < r - _overlapTolerance || position.Y < r - _overlapTolerance ||
		    position.X > mapWidth - r + _overlapTolerance || position.Y > mapHeight - r + _overlapTolerance)
			return true;

		var threshold = FixedMath.Max(Fixed64.Zero, r - _overlapTolerance);
		var thresholdSq = threshold * threshold;
		var (minX, minY, maxX, maxY) = GetTileRange(position, r);

		for (var y = minY; y <= maxY; y++)
		for (var x = minX; x <= maxX; x++)
		{
			if (IsTilePassable(x, y, mask, collisionLayer, enableCollision)) continue;

			var tileMinX = (Fixed64)x * _tileSize;
			var tileMinY = (Fixed64)y * _tileSize;
			var closestX = FixedMath.Clamp(position.X, tileMinX, tileMinX + _tileSize);
			var closestY = FixedMath.Clamp(position.Y, tileMinY, tileMinY + _tileSize);
			var dx = position.X - closestX;
			var dy = position.Y - closestY;
			if (dx * dx + dy * dy < thresholdSq) return true;
		}

		return false;
	}

	public Vector2d ComputeWallNormal(
		Vector2d position,
		PassageMask mask,
		int radius,
		Fixed64 probeMargin,
		bool enableCollision = true)
		=> ComputeWallNormal(position, mask, SpatialLayers.DefaultFromPassage(mask), radius, probeMargin, enableCollision);

	public Vector2d ComputeWallNormal(
		Vector2d position,
		PassageMask mask,
		SpatialLayer collisionLayer,
		int radius,
		Fixed64 probeMargin,
		bool enableCollision = true)
	{
		if (probeMargin <= Fixed64.Zero) return Vector2d.Zero;

		var effectiveRadius = enableCollision ? Math.Max(0, radius) : 0;
		var probeRadius = (Fixed64)effectiveRadius + probeMargin;
		var probeRadiusSq = probeRadius * probeRadius;
		var mapWidth = (Fixed64)(Map.Width * GameMap.TileSize);
		var mapHeight = (Fixed64)(Map.Height * GameMap.TileSize);
		var normal = Vector2d.Zero;

		if (position.X < probeRadius)
		{
			var weight = FixedMath.Clamp((probeRadius - position.X) / probeMargin, Fixed64.Zero, Fixed64.One);
			normal += new Vector2d(weight, Fixed64.Zero);
		}
		if (mapWidth - position.X < probeRadius)
		{
			var weight = FixedMath.Clamp((probeRadius - (mapWidth - position.X)) / probeMargin, Fixed64.Zero, Fixed64.One);
			normal += new Vector2d(-weight, Fixed64.Zero);
		}
		if (position.Y < probeRadius)
		{
			var weight = FixedMath.Clamp((probeRadius - position.Y) / probeMargin, Fixed64.Zero, Fixed64.One);
			normal += new Vector2d(Fixed64.Zero, weight);
		}
		if (mapHeight - position.Y < probeRadius)
		{
			var weight = FixedMath.Clamp((probeRadius - (mapHeight - position.Y)) / probeMargin, Fixed64.Zero, Fixed64.One);
			normal += new Vector2d(Fixed64.Zero, -weight);
		}

		var (minX, minY, maxX, maxY) = GetTileRange(position, probeRadius);

		for (var y = minY; y <= maxY; y++)
		for (var x = minX; x <= maxX; x++)
		{
			if (IsTilePassable(x, y, mask, collisionLayer, enableCollision)) continue;

			var tileMinX = (Fixed64)x * _tileSize;
			var tileMinY = (Fixed64)y * _tileSize;
			var tileMaxX = tileMinX + _tileSize;
			var tileMaxY = tileMinY + _tileSize;
			var closestX = FixedMath.Clamp(position.X, tileMinX, tileMaxX);
			var closestY = FixedMath.Clamp(position.Y, tileMinY, tileMaxY);
			var dx = position.X - closestX;
			var dy = position.Y - closestY;
			var distSq = dx * dx + dy * dy;

			if (distSq >= probeRadiusSq) continue;

			if (distSq == Fixed64.Zero)
			{
				var toLeft = position.X - tileMinX;
				var toRight = tileMaxX - position.X;
				var toTop = position.Y - tileMinY;
				var toBottom = tileMaxY - position.Y;

				var leftOpen = IsTilePassable(x - 1, y, mask, collisionLayer, enableCollision);
				var rightOpen = IsTilePassable(x + 1, y, mask, collisionLayer, enableCollision);
				var topOpen = IsTilePassable(x, y - 1, mask, collisionLayer, enableCollision);
				var bottomOpen = IsTilePassable(x, y + 1, mask, collisionLayer, enableCollision);

				if (!leftOpen && !rightOpen && !topOpen && !bottomOpen)
				{
					leftOpen = true;
					rightOpen = true;
					topOpen = true;
					bottomOpen = true;
				}

				var minDist = Fixed64.MaxValue;
				var side = 0;
				if (leftOpen && toLeft < minDist) { minDist = toLeft; side = 1; }
				if (rightOpen && toRight < minDist) { minDist = toRight; side = 2; }
				if (topOpen && toTop < minDist) { minDist = toTop; side = 3; }
				if (bottomOpen && toBottom < minDist) { minDist = toBottom; side = 4; }

				normal += side switch
				{
					1 => new Vector2d(-Fixed64.One, Fixed64.Zero),
					2 => new Vector2d(Fixed64.One, Fixed64.Zero),
					3 => new Vector2d(Fixed64.Zero, -Fixed64.One),
					_ => new Vector2d(Fixed64.Zero, Fixed64.One),
				};
				continue;
			}

			var dist = FixedMath.Sqrt(distSq);
			var weight = FixedMath.Clamp((probeRadius - dist) / probeMargin, Fixed64.Zero, Fixed64.One);
			normal += new Vector2d(dx / dist, dy / dist) * weight;
		}

		return normal.MagnitudeSquared > Fixed64.Zero ? normal.Normalized : Vector2d.Zero;
	}

	public Vector2d MoveWithTerrainCollision(
		Vector2d start,
		Vector2d displacement,
		PassageMask mask,
		int radius,
		bool enableCollision = true)
		=> MoveWithTerrainCollision(start, displacement, mask, SpatialLayers.DefaultFromPassage(mask), radius, enableCollision);

	public Vector2d MoveWithTerrainCollision(
		Vector2d start,
		Vector2d displacement,
		PassageMask mask,
		SpatialLayer collisionLayer,
		int radius,
		bool enableCollision = true)
	{
		var effectiveRadius = enableCollision ? Math.Max(0, radius) : 0;

		if (displacement.MagnitudeSquared == Fixed64.Zero)
		{
			return OverlapsBlockedTile(start, mask, collisionLayer, effectiveRadius, enableCollision)
				? ResolveTerrainCollision(start, start, mask, collisionLayer, effectiveRadius, enableCollision)
				: start;
		}

		var maxStep = ComputeMaxStep(effectiveRadius);
		var length = displacement.Magnitude;
		var steps = Math.Clamp(CeilToInt(length / maxStep), 1, MaxSubSteps);
		var stepDelta = displacement / (Fixed64)steps;
		var current = start;

		for (var i = 0; i < steps; i++)
		{
			var next = ResolveTerrainCollision(current + stepDelta, current, mask, collisionLayer, effectiveRadius, enableCollision);
			if ((next - current).MagnitudeSquared == Fixed64.Zero) break;
			current = next;
		}

		return current;
	}

	public bool HasLineOfSight(
		Vector2d start,
		Vector2d end,
		PassageMask mask,
		int radius,
		bool enableCollision = true)
		=> HasLineOfSight(start, end, mask, SpatialLayers.DefaultFromPassage(mask), radius, enableCollision);

	public bool HasLineOfSight(
		Vector2d start,
		Vector2d end,
		PassageMask mask,
		SpatialLayer collisionLayer,
		int radius,
		bool enableCollision = true)
	{
		var effectiveRadius = enableCollision ? Math.Max(0, radius) : 0;
		var delta = end - start;
		var lengthSq = delta.MagnitudeSquared;
		if (lengthSq == Fixed64.Zero) return !OverlapsBlockedTile(end, mask, collisionLayer, effectiveRadius, enableCollision);

		var maxStep = ComputeMaxStep(effectiveRadius);
		var length = FixedMath.Sqrt(lengthSq);
		var steps = Math.Max(1, CeilToInt(length / maxStep));

		for (var i = 1; i <= steps; i++)
		{
			var sample = i == steps ? end : start + delta * ((Fixed64)i / (Fixed64)steps);
			if (OverlapsBlockedTile(sample, mask, collisionLayer, effectiveRadius, enableCollision)) return false;
		}

		return true;
	}

	private static int CeilToInt(Fixed64 value)
	{
		var floor = FixedMath.Floor(value);
		return floor < value ? (int)floor + 1 : (int)floor;
	}

	private static Fixed64 ComputeMaxStep(int effectiveRadius)
		=> effectiveRadius > 0
			? FixedMath.Max((Fixed64)4, (Fixed64)effectiveRadius * Fixed64.Half)
			: (Fixed64)8;

	private (int MinX, int MinY, int MaxX, int MaxY) GetTileRange(Vector2d position, Fixed64 reach)
	{
		var maxWorldX = (Fixed64)(Map.Width * GameMap.TileSize);
		var maxWorldY = (Fixed64)(Map.Height * GameMap.TileSize);
		var minX = Math.Clamp((int)FixedMath.Floor(FixedMath.Clamp(position.X - reach, Fixed64.Zero, maxWorldX) / _tileSize), 0, Map.Width - 1);
		var minY = Math.Clamp((int)FixedMath.Floor(FixedMath.Clamp(position.Y - reach, Fixed64.Zero, maxWorldY) / _tileSize), 0, Map.Height - 1);
		var maxX = Math.Clamp((int)FixedMath.Floor(FixedMath.Clamp(position.X + reach, Fixed64.Zero, maxWorldX) / _tileSize), 0, Map.Width - 1);
		var maxY = Math.Clamp((int)FixedMath.Floor(FixedMath.Clamp(position.Y + reach, Fixed64.Zero, maxWorldY) / _tileSize), 0, Map.Height - 1);
		return (minX, minY, maxX, maxY);
	}

	private Vector2d ClampToMap(Vector2d position, Fixed64 r)
	{
		var mapWidth = (Fixed64)(Map.Width * GameMap.TileSize);
		var mapHeight = (Fixed64)(Map.Height * GameMap.TileSize);
		var minX = FixedMath.Min(r, mapWidth * Fixed64.Half);
		var maxX = FixedMath.Max(minX, mapWidth - r);
		var minY = FixedMath.Min(r, mapHeight * Fixed64.Half);
		var maxY = FixedMath.Max(minY, mapHeight - r);
		return new Vector2d(
			FixedMath.Clamp(position.X, minX, maxX),
			FixedMath.Clamp(position.Y, minY, maxY));
	}

	private Vector2d ResolveTerrainCollision(
		Vector2d candidate,
		Vector2d fallback,
		PassageMask mask,
		SpatialLayer collisionLayer,
		int effectiveRadius,
		bool enableCollision)
	{
		var mapWidth = (Fixed64)(Map.Width * GameMap.TileSize);
		var mapHeight = (Fixed64)(Map.Height * GameMap.TileSize);

		if (effectiveRadius == 0)
		{
			var maxX = FixedMath.Max(Fixed64.Zero, mapWidth - _pointEpsilon);
			var maxY = FixedMath.Max(Fixed64.Zero, mapHeight - _pointEpsilon);
			var clamped = new Vector2d(
				FixedMath.Clamp(candidate.X, Fixed64.Zero, maxX),
				FixedMath.Clamp(candidate.Y, Fixed64.Zero, maxY));
			var tile = Map.WorldToTile(clamped);
			if (IsTilePassable(tile.X, tile.Y, mask, collisionLayer, enableCollision)) return clamped;

			var slideX = new Vector2d(clamped.X, FixedMath.Clamp(fallback.Y, Fixed64.Zero, maxY));
			var slideXTile = Map.WorldToTile(slideX);
			if (IsTilePassable(slideXTile.X, slideXTile.Y, mask, collisionLayer, enableCollision)) return slideX;

			var slideY = new Vector2d(FixedMath.Clamp(fallback.X, Fixed64.Zero, maxX), clamped.Y);
			var slideYTile = Map.WorldToTile(slideY);
			if (IsTilePassable(slideYTile.X, slideYTile.Y, mask, collisionLayer, enableCollision)) return slideY;

			return fallback;
		}

		var r = (Fixed64)effectiveRadius;
		var resolved = Depenetrate(candidate, r, mask, collisionLayer, enableCollision);
		var resolvedPen = MaxBlockedPenetration(resolved, r, mask, collisionLayer, enableCollision);
		if (resolvedPen <= _overlapTolerance) return resolved;

		var fallbackPen = MaxBlockedPenetration(fallback, r, mask, collisionLayer, enableCollision);
		var slideXPos = Depenetrate(new Vector2d(candidate.X, fallback.Y), r, mask, collisionLayer, enableCollision);
		var slideXPen = MaxBlockedPenetration(slideXPos, r, mask, collisionLayer, enableCollision);
		var slideYPos = Depenetrate(new Vector2d(fallback.X, candidate.Y), r, mask, collisionLayer, enableCollision);
		var slideYPen = MaxBlockedPenetration(slideYPos, r, mask, collisionLayer, enableCollision);

		var bestPos = fallback;
		var bestPen = fallbackPen;
		var bestValid = false;
		var bestMoveSq = Fixed64.Zero;

		ConsiderSlide(slideXPos, slideXPen, fallback, ref bestPos, ref bestPen, ref bestValid, ref bestMoveSq);
		ConsiderSlide(slideYPos, slideYPen, fallback, ref bestPos, ref bestPen, ref bestValid, ref bestMoveSq);

		if (bestValid) return bestPos;
		if (fallbackPen > _overlapTolerance && resolvedPen < bestPen) return resolved;
		return bestPen < fallbackPen ? bestPos : fallback;
	}

	private static void ConsiderSlide(
		Vector2d candidate,
		Fixed64 penetration,
		Vector2d fallback,
		ref Vector2d bestPos,
		ref Fixed64 bestPen,
		ref bool bestValid,
		ref Fixed64 bestMoveSq)
	{
		var isValid = penetration <= _overlapTolerance;
		var moveSq = (candidate - fallback).MagnitudeSquared;

		if (isValid)
		{
			if (!bestValid || moveSq > bestMoveSq)
			{
				bestPos = candidate;
				bestPen = penetration;
				bestValid = true;
				bestMoveSq = moveSq;
			}
			return;
		}

		if (!bestValid && (penetration < bestPen || penetration == bestPen && moveSq > bestMoveSq))
		{
			bestPos = candidate;
			bestPen = penetration;
			bestMoveSq = moveSq;
		}
	}

	private Vector2d Depenetrate(Vector2d position, Fixed64 r, PassageMask mask, SpatialLayer collisionLayer, bool enableCollision)
	{
		var threshold = FixedMath.Max(Fixed64.Zero, r - _overlapTolerance);
		var thresholdSq = threshold * threshold;
		var current = ClampToMap(position, r);

		for (var pass = 0; pass < MaxDepenetratePasses; pass++)
		{
			var bestPen = Fixed64.Zero;
			var hasContact = false;
			var contactType = 0; // 1 = exact X, 2 = exact Y, 3 = corner push
			var snapValue = Fixed64.Zero;
			var pushVector = Vector2d.Zero;

			var (minX, minY, maxX, maxY) = GetTileRange(current, r);

			for (var y = minY; y <= maxY; y++)
			for (var x = minX; x <= maxX; x++)
			{
				if (IsTilePassable(x, y, mask, collisionLayer, enableCollision)) continue;

				var tileMinX = (Fixed64)x * _tileSize;
				var tileMinY = (Fixed64)y * _tileSize;
				var tileMaxX = tileMinX + _tileSize;
				var tileMaxY = tileMinY + _tileSize;
				var closestX = FixedMath.Clamp(current.X, tileMinX, tileMaxX);
				var closestY = FixedMath.Clamp(current.Y, tileMinY, tileMaxY);
				var dx = current.X - closestX;
				var dy = current.Y - closestY;
				var distSq = dx * dx + dy * dy;

				if (distSq >= thresholdSq) continue;

				if (distSq == Fixed64.Zero)
				{
					var toLeft = current.X - tileMinX;
					var toRight = tileMaxX - current.X;
					var toTop = current.Y - tileMinY;
					var toBottom = tileMaxY - current.Y;

					var leftOpen = IsTilePassable(x - 1, y, mask, collisionLayer, enableCollision);
					var rightOpen = IsTilePassable(x + 1, y, mask, collisionLayer, enableCollision);
					var topOpen = IsTilePassable(x, y - 1, mask, collisionLayer, enableCollision);
					var bottomOpen = IsTilePassable(x, y + 1, mask, collisionLayer, enableCollision);

					if (!leftOpen && !rightOpen && !topOpen && !bottomOpen)
					{
						leftOpen = true;
						rightOpen = true;
						topOpen = true;
						bottomOpen = true;
					}

					var minEdge = Fixed64.MaxValue;
					var side = 0;
					if (leftOpen && toLeft < minEdge) { minEdge = toLeft; side = 1; }
					if (rightOpen && toRight < minEdge) { minEdge = toRight; side = 2; }
					if (topOpen && toTop < minEdge) { minEdge = toTop; side = 3; }
					if (bottomOpen && toBottom < minEdge) { minEdge = toBottom; side = 4; }

					var pen = r + minEdge;
					if (pen <= bestPen) continue;

					bestPen = pen;
					hasContact = true;
					switch (side)
					{
						case 1: contactType = 1; snapValue = tileMinX - r; break;
						case 2: contactType = 1; snapValue = tileMaxX + r; break;
						case 3: contactType = 2; snapValue = tileMinY - r; break;
						default: contactType = 2; snapValue = tileMaxY + r; break;
					}
				}
				else if (dy == Fixed64.Zero)
				{
					var pen = r - FixedMath.Abs(dx);
					if (pen <= bestPen) continue;

					bestPen = pen;
					hasContact = true;
					contactType = 1;
					snapValue = dx > Fixed64.Zero ? tileMaxX + r : tileMinX - r;
				}
				else if (dx == Fixed64.Zero)
				{
					var pen = r - FixedMath.Abs(dy);
					if (pen <= bestPen) continue;

					bestPen = pen;
					hasContact = true;
					contactType = 2;
					snapValue = dy > Fixed64.Zero ? tileMaxY + r : tileMinY - r;
				}
				else
				{
					var dist = FixedMath.Sqrt(distSq);
					var pen = r - dist;
					if (pen <= bestPen) continue;

					bestPen = pen;
					hasContact = true;
					contactType = 3;
					pushVector = new Vector2d(dx / dist, dy / dist) * (pen + _cornerPushBias);
				}
			}

			if (!hasContact) break;

			current = contactType switch
			{
				1 => new Vector2d(snapValue, current.Y),
				2 => new Vector2d(current.X, snapValue),
				_ => current + pushVector,
			};
			current = ClampToMap(current, r);
		}

		return current;
	}

	private Fixed64 MaxBlockedPenetration(Vector2d position, Fixed64 r, PassageMask mask, SpatialLayer collisionLayer, bool enableCollision)
	{
		var mapWidth = (Fixed64)(Map.Width * GameMap.TileSize);
		var mapHeight = (Fixed64)(Map.Height * GameMap.TileSize);
		var maxPen = Fixed64.Zero;

		maxPen = FixedMath.Max(maxPen, r - position.X);
		maxPen = FixedMath.Max(maxPen, position.X - (mapWidth - r));
		maxPen = FixedMath.Max(maxPen, r - position.Y);
		maxPen = FixedMath.Max(maxPen, position.Y - (mapHeight - r));

		var rSq = r * r;
		var (minX, minY, maxX, maxY) = GetTileRange(position, r);

		for (var y = minY; y <= maxY; y++)
		for (var x = minX; x <= maxX; x++)
		{
			if (IsTilePassable(x, y, mask, collisionLayer, enableCollision)) continue;

			var tileMinX = (Fixed64)x * _tileSize;
			var tileMinY = (Fixed64)y * _tileSize;
			var tileMaxX = tileMinX + _tileSize;
			var tileMaxY = tileMinY + _tileSize;
			var closestX = FixedMath.Clamp(position.X, tileMinX, tileMaxX);
			var closestY = FixedMath.Clamp(position.Y, tileMinY, tileMaxY);
			var dx = position.X - closestX;
			var dy = position.Y - closestY;
			var distSq = dx * dx + dy * dy;

			if (distSq >= rSq) continue;

			var pen = distSq == Fixed64.Zero
				? r + FixedMath.Min(
					FixedMath.Min(position.X - tileMinX, tileMaxX - position.X),
					FixedMath.Min(position.Y - tileMinY, tileMaxY - position.Y))
				: r - FixedMath.Sqrt(distSq);
			if (pen > maxPen) maxPen = pen;
		}

		return maxPen;
	}

	public Vector2d TileCenter(int tileX, int tileY) => Map.TileCenter(tileX, tileY);
}

public sealed class EntityPath(List<Vector2d> waypoints, long targetTile)
{

	public List<Vector2d> Waypoints { get; } = waypoints;
	public long TargetTile { get; } = targetTile;
	public int Index { get; set; }
	public int RepathAttempts { get; set; }
	public int StuckFrames { get; set; }
	public Fixed64 BestGoalDistance { get; set; } = Fixed64.MaxValue;
}