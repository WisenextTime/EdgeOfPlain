using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

using EntityHandle = EdgeOfPlain.Core.Game.Worlds.EntityHandle;

namespace EdgeOfPlain.Content.Base.Systems;

public sealed class MovementSystem : IFrameSystem
{
	private static readonly Fixed64 _turnThreshold = (Fixed64)0.05;
	private static readonly Fixed64 _intermediateArriveRadius = (Fixed64)12;
	private static readonly Fixed64 _arriveRadius = (Fixed64)24;
	private static readonly Fixed64 _congestionArriveRadius = (Fixed64)48;
	private static readonly Fixed64 _wallProbeMargin = (Fixed64)8;
	private static readonly Fixed64 _maxSeparationPush = (Fixed64)6;
	private const int StuckFrameLimit = 90;
	private const int MaxRepathAttempts = 3;
	private const int SeparationIterations = 2;

	private static readonly QueryDescription _colliderQuery =
		new QueryDescription().WithAll<TransformComponent, CollisionComponent>();

	private readonly List<EntityHandle> _arrived = [];
	private readonly List<EntityHandle> _repath = [];
	private readonly List<EntityHandle> _activeMovers = [];
	private readonly List<(EntityHandle Handle, StableEntityId StableId, EntityPath Path)> _orderedPaths = [];
	private readonly List<int> _neighborBuffer = [];
	private readonly SpatialColliderGrid _grid = new();

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		if (delta <= Fixed64.Zero) return;

		var state = gameWorld.Pathfinding;
		if (state.Count == 0) return;

		_grid.Populate(gameWorld);
		_activeMovers.Clear();
		_orderedPaths.Clear();

		foreach (var (handle, path) in state.Paths)
		{
			var stableId = gameWorld.TryGetStableId(handle.Value, out var resolved)
				? resolved
				: StableEntityId.None;
			_orderedPaths.Add((handle, stableId, path));
		}

		_orderedPaths.Sort(static (left, right) => left.StableId.CompareTo(right.StableId));

		for (var pathIndex = 0; pathIndex < _orderedPaths.Count; pathIndex++)
		{
			var (handle, selfStableId, path) = _orderedPaths[pathIndex];
			var entity = handle.Value;
			if (!entity.IsAlive() || path.Index >= path.Waypoints.Count)
			{
				path.StuckFrames = 0;
				path.BestGoalDistance = Fixed64.MaxValue;
				_arrived.Add(handle);
				continue;
			}

			if (!entity.TryGet<TransformComponent>(out var transform) ||
			    !entity.TryGet<VelocityComponent>(out var velocity))
			{
				path.StuckFrames = 0;
				path.BestGoalDistance = Fixed64.MaxValue;
				continue;
			}

			var hasNav = entity.TryGet<NavigationMaskComponent>(out var nav);
			if (!hasNav || !nav.CanMove || nav.ActivePassage == PassageMask.None)
			{
				velocity.Velocity = Fixed64.Zero;
				entity.Set(velocity);
				path.StuckFrames = 0;
				path.BestGoalDistance = Fixed64.MaxValue;
				continue;
			}

			var moveMask = nav.ActivePassage;
			var collisionLayer = entity.TryGet<SpatialLayerComponent>(out var layerComp)
				? layerComp.CollisionLayer
				: SpatialLayer.Ground;
			var enableCollision = entity.TryGet<CollisionComponent>(out var collision) && collision.EnableCollision;
			var effectiveRadius = enableCollision ? Math.Max(0, collision.Radius) : 0;

			while (path.Index + 1 < path.Waypoints.Count &&
			       state.HasLineOfSight(transform.Position, path.Waypoints[path.Index + 1], moveMask, collisionLayer, effectiveRadius, enableCollision))
			{
				path.Index++;
			}

			var waypoint = path.Waypoints[path.Index];
			var direction = waypoint - transform.Position;
			var distance = direction.Magnitude;

			var desired = direction.MagnitudeSquared > Fixed64.Zero ? direction.Normalized : Vector2d.Zero;
			var (avoidance, avoidanceStrength) = enableCollision
				? SteerAroundObstacles(entity, selfStableId, transform.Position, desired, effectiveRadius, collisionLayer)
				: (Vector2d.Zero, Fixed64.Zero);
			var avoidanceActive = avoidance.MagnitudeSquared > (Fixed64)0.01;

			if (avoidanceActive)
			{
				var wallNormal = state.ComputeWallNormal(
					transform.Position, moveMask, collisionLayer, effectiveRadius, _wallProbeMargin, enableCollision);
				if (wallNormal.MagnitudeSquared > Fixed64.Zero)
				{
					var intoWall = Vector2d.Dot(avoidance, wallNormal);
					if (intoWall < Fixed64.Zero) avoidance -= wallNormal * intoWall;
					avoidanceActive = avoidance.MagnitudeSquared > (Fixed64)0.01;
				}
			}

			var isLastWaypoint = path.Index == path.Waypoints.Count - 1;
			var arriveThreshold = isLastWaypoint ? _arriveRadius : _intermediateArriveRadius;

			if (distance <= arriveThreshold || isLastWaypoint && avoidanceActive && distance <= _congestionArriveRadius)
			{
				path.Index++;

				if (path.Index >= path.Waypoints.Count)
				{
					velocity.Velocity = Fixed64.Zero;
					entity.Set(velocity);
					path.StuckFrames = 0;
					path.BestGoalDistance = Fixed64.MaxValue;
					_arrived.Add(handle);
				}

				continue;
			}

			desired += avoidance;

			desired = (desired.MagnitudeSquared < (Fixed64)0.0001 ? direction : desired).Normalized;

			var desiredAngle = FixedMath.Atan2(desired.Y, desired.X);
			var angleDiff = AngleExtension.Normalize(desiredAngle - transform.Rotation);

			var targetSpeed = velocity.MaxVelocity;

			if (avoidanceActive)
				targetSpeed = FixedMath.Min(targetSpeed,
					velocity.MaxVelocity * (Fixed64.One - avoidanceStrength * (Fixed64)0.75));

			if (isLastWaypoint)
				targetSpeed = FixedMath.Min(targetSpeed,
					velocity.MaxVelocity * FixedMath.Clamp(distance / (Fixed64)120, (Fixed64)0.15, Fixed64.One));

			Vector2d heading;

			if (!avoidanceActive && velocity.AlignBeforeTurn && FixedMath.Abs(angleDiff) > _turnThreshold)
			{
				transform.Rotation = AngleExtension.MoveTowardsAngle(
					transform.Rotation,
					desiredAngle,
					velocity.RotationalVelocity * delta);

				velocity.Velocity = MoveVelocity(
					velocity.Velocity,
					Fixed64.Zero,
					velocity.Acceleration,
					delta);

				heading = new Vector2d(FixedMath.Cos(transform.Rotation), FixedMath.Sin(transform.Rotation));
			}
			else
			{
				transform.Rotation = AngleExtension.MoveTowardsAngle(
					transform.Rotation,
					desiredAngle,
					velocity.RotationalVelocity * delta);

				velocity.Velocity = MoveVelocity(
					velocity.Velocity,
					targetSpeed,
					velocity.Acceleration,
					delta);

				heading = new Vector2d(FixedMath.Cos(transform.Rotation), FixedMath.Sin(transform.Rotation));
				var displacement = heading * velocity.Velocity * delta;
				transform.Position = state.MoveWithTerrainCollision(
					transform.Position, displacement, moveMask, collisionLayer, effectiveRadius, enableCollision);
			}

			entity.Set(transform);
			entity.Set(velocity);
			LocomotionSystem.SyncSurfaceLayerIfNeeded(gameWorld, entity, transform.Position);

			if (enableCollision)
			{
				_grid.UpdateEntry(entity, transform.Position, heading, velocity.Velocity);
				if (effectiveRadius > 0) _activeMovers.Add(handle);
			}

			var goalDistance = transform.Position.Distance(path.Waypoints[^1]);

			if (path.BestGoalDistance == Fixed64.MaxValue)
				path.BestGoalDistance = goalDistance;

			if (goalDistance < path.BestGoalDistance - (Fixed64)0.5)
			{
				path.BestGoalDistance = goalDistance;
				path.StuckFrames = 0;
			}
			else
			{
				if (goalDistance < path.BestGoalDistance) path.BestGoalDistance = goalDistance;
				path.StuckFrames++;
			}

			if (path.StuckFrames > StuckFrameLimit)
			{
				if (path.RepathAttempts < MaxRepathAttempts)
				{
					path.RepathAttempts++;
					path.StuckFrames = 0;
					path.BestGoalDistance = Fixed64.MaxValue;
					_repath.Add(handle);
				}
				else
				{
					velocity.Velocity = Fixed64.Zero;
					entity.Set(velocity);
					path.StuckFrames = 0;
					path.BestGoalDistance = Fixed64.MaxValue;
					_arrived.Add(handle);
				}
			}
		}

		SeparateOverlappingUnits(gameWorld, state);

		foreach (var handle in _arrived) state.ClearPath(handle);

		foreach (var handle in _repath) state.ComputePath(handle);

		_arrived.Clear();
		_repath.Clear();
		_activeMovers.Clear();
		_orderedPaths.Clear();
	}

	private static Fixed64 MoveVelocity(Fixed64 current, Fixed64 target, Fixed64 acceleration, Fixed64 delta)
	{
		if (acceleration <= Fixed64.Zero) return target;

		return current + FixedMath.Clamp(
			target - current,
			-acceleration * delta,
			acceleration * delta);
	}

	private static bool SharesCollisionLayer(SpatialLayer a, SpatialLayer b)
		=> (a & b) != SpatialLayer.None;

	private (Vector2d Avoidance, Fixed64 Strength) SteerAroundObstacles(
		Entity self,
		StableEntityId selfStableId,
		Vector2d position,
		Vector2d desired,
		int selfRadius,
		SpatialLayer selfLayer)
	{
		var avoidance = Vector2d.Zero;
		var strength = Fixed64.Zero;
		var maxCombined = (long)selfRadius + _grid.MaxRadius;
		if (maxCombined <= 0) return (avoidance, strength);

		var queryRadius = (Fixed64)Math.Min(maxCombined * 2, int.MaxValue);
		_grid.QueryNeighbors(position, queryRadius, _neighborBuffer);

		for (var i = 0; i < _neighborBuffer.Count; i++)
		{
			ref readonly var other = ref _grid.GetEntry(_neighborBuffer[i]);
			if (other.Entity == self) continue;
			if (!SharesCollisionLayer(selfLayer, other.CollisionLayer)) continue;

			var combinedRadius = (long)selfRadius + other.Radius;
			if (combinedRadius == 0) continue;

			var separationRadius = (Fixed64)Math.Min(combinedRadius, int.MaxValue);
			var avoidRadius = (Fixed64)Math.Min(combinedRadius * 2, int.MaxValue);

			var offset = other.Position - position;
			var squared = offset.MagnitudeSquared;

			if (squared < (Fixed64)1)
			{
				var separationDirection = desired.MagnitudeSquared > Fixed64.Zero
					? new Vector2d(-desired.Y, desired.X) : new Vector2d(Fixed64.Zero, Fixed64.One);
				avoidance += (selfStableId.CompareTo(other.StableId) < 0 ? separationDirection : -separationDirection) * (Fixed64)2;
				strength = Fixed64.One;
				continue;
			}

			var distance = FixedMath.Sqrt(squared);
			if (distance > avoidRadius) continue;

			var radialStrength = Fixed64.One - distance / separationRadius;

			if (radialStrength > Fixed64.Zero)
			{
				avoidance += (-offset).Normalized * radialStrength * (Fixed64)2;
				strength = FixedMath.Max(strength, radialStrength);
			}

			var ahead = Vector2d.Dot(offset, desired);
			if (ahead <= Fixed64.Zero) continue;

			var lateral = offset - desired * ahead;
			if (lateral.Magnitude >= separationRadius) continue;

			if (other.Speed > (Fixed64)1 && Vector2d.Dot(other.Heading, desired) > (Fixed64)0.9)
				continue;

			var lateralLength = lateral.Magnitude;

			var side = new Vector2d(-desired.Y, desired.X);
			var cross = desired.X * offset.Y - desired.Y * offset.X;
			if (cross > Fixed64.Zero) side = -side;

			var away = lateralLength < (Fixed64)1 ? side : (-lateral).Normalized;
			var lateralStrength = (Fixed64.One - distance / avoidRadius) * (Fixed64.One - lateralLength / separationRadius);

			avoidance += away * lateralStrength;
			strength = FixedMath.Max(strength, lateralStrength);
		}

		return (avoidance, strength);
	}

	private void SeparateOverlappingUnits(GameWorld gameWorld, WorldPathfinding state)
	{
		if (_activeMovers.Count == 0) return;

		for (var iteration = 0; iteration < SeparationIterations; iteration++)
		{
			_grid.RebuildBuckets();

			for (var i = 0; i < _activeMovers.Count; i++)
			{
				var self = _activeMovers[i].Value;
				if (!self.IsAlive() || !_grid.TryGetIndex(self, out var selfIndex)) continue;

				ref var selfEntry = ref _grid.GetEntry(selfIndex);
				if (!selfEntry.IsMovable || selfEntry.Radius <= 0) continue;

				var maxCombined = (long)selfEntry.Radius + _grid.MaxRadius;
				if (maxCombined <= 0) continue;

				var queryRadius = (Fixed64)Math.Min(maxCombined, int.MaxValue);
				_grid.QueryNeighbors(selfEntry.Position, queryRadius, _neighborBuffer);

				for (var j = 0; j < _neighborBuffer.Count; j++)
				{
					var otherIndex = _neighborBuffer[j];
					if (otherIndex == selfIndex) continue;

					ref var otherEntry = ref _grid.GetEntry(otherIndex);
					if (!otherEntry.Entity.IsAlive()) continue;
					if (!SharesCollisionLayer(selfEntry.CollisionLayer, otherEntry.CollisionLayer)) continue;

					var combinedRadius = (long)selfEntry.Radius + otherEntry.Radius;
					if (combinedRadius == 0) continue;

					var minDist = (Fixed64)Math.Min(combinedRadius, int.MaxValue);
					var offset = otherEntry.Position - selfEntry.Position;
					var distSq = offset.MagnitudeSquared;

					if (distSq >= minDist * minDist) continue;

					Vector2d direction;
					Fixed64 dist;

					if (distSq < (Fixed64)1)
					{
						var angle = selfEntry.StableId.CompareTo(otherEntry.StableId) < 0 ? Fixed64.Zero : Fixed64.Pi;
						direction = new Vector2d(FixedMath.Cos(angle), FixedMath.Sin(angle));
						dist = Fixed64.Zero;
					}
					else
					{
						dist = FixedMath.Sqrt(distSq);
						direction = offset / dist;
					}

					var overlap = minDist - dist;
					if (overlap <= Fixed64.Zero) continue;

					if (otherEntry.IsMovable)
					{
						var push = FixedMath.Min(overlap * Fixed64.Half, _maxSeparationPush);
						var newSelfPos = state.MoveWithTerrainCollision(
							selfEntry.Position, -direction * push, selfEntry.ActivePassage, selfEntry.CollisionLayer, selfEntry.Radius);
						var newOtherPos = state.MoveWithTerrainCollision(
							otherEntry.Position, direction * push, otherEntry.ActivePassage, otherEntry.CollisionLayer, otherEntry.Radius);

						if (newSelfPos != selfEntry.Position)
						{
							selfEntry.Position = newSelfPos;
							var selfTransform = self.Get<TransformComponent>();
							selfTransform.Position = newSelfPos;
							self.Set(selfTransform);
							LocomotionSystem.SyncSurfaceLayerIfNeeded(gameWorld, self, newSelfPos);
						}

						if (newOtherPos != otherEntry.Position)
						{
							otherEntry.Position = newOtherPos;
							var otherTransform = otherEntry.Entity.Get<TransformComponent>();
							otherTransform.Position = newOtherPos;
							otherEntry.Entity.Set(otherTransform);
							LocomotionSystem.SyncSurfaceLayerIfNeeded(gameWorld, otherEntry.Entity, newOtherPos);
						}
					}
					else
					{
						var push = FixedMath.Min(overlap, _maxSeparationPush);
						var newSelfPos = state.MoveWithTerrainCollision(
							selfEntry.Position, -direction * push, selfEntry.ActivePassage, selfEntry.CollisionLayer, selfEntry.Radius);

						if (newSelfPos != selfEntry.Position)
						{
							selfEntry.Position = newSelfPos;
							var selfTransform = self.Get<TransformComponent>();
							selfTransform.Position = newSelfPos;
							self.Set(selfTransform);
							LocomotionSystem.SyncSurfaceLayerIfNeeded(gameWorld, self, newSelfPos);
						}
					}
				}
			}
		}
	}

	private struct ColliderEntry
	{
		public Entity Entity;
		public StableEntityId StableId;
		public Vector2d Position;
		public Vector2d Heading;
		public Fixed64 Speed;
		public int Radius;
		public PassageMask ActivePassage;
		public SpatialLayer CollisionLayer;
		public bool IsMovable;
	}

	private sealed class SpatialColliderGrid
	{
		private static readonly Fixed64 _cellSize = (Fixed64)64;

		private readonly List<ColliderEntry> _entries = [];
		private readonly Dictionary<Entity, int> _indexByEntity = [];
		private readonly Dictionary<long, List<int>> _buckets = [];
		private readonly List<List<int>> _activeBuckets = [];
		private readonly Stack<List<int>> _bucketPool = [];

		public int MaxRadius { get; private set; }

		public void Populate(GameWorld gameWorld)
		{
			_entries.Clear();
			_indexByEntity.Clear();
			ClearBuckets();
			MaxRadius = 0;

			var forEach = new CollectCollidersForEach(gameWorld, _entries);
			gameWorld.World.InlineEntityQuery<CollectCollidersForEach, TransformComponent, CollisionComponent>(
				in _colliderQuery, ref forEach);
			MaxRadius = forEach.MaxRadius;

			_entries.Sort(static (left, right) =>
			{
				var idCompare = left.StableId.CompareTo(right.StableId);
				if (idCompare != 0) return idCompare;
				var xCompare = left.Position.X.CompareTo(right.Position.X);
				if (xCompare != 0) return xCompare;
				return left.Position.Y.CompareTo(right.Position.Y);
			});

			for (var i = 0; i < _entries.Count; i++)
			{
				_indexByEntity[_entries[i].Entity] = i;
				InsertIntoBucket(i, _entries[i].Position);
			}
		}

		public void RebuildBuckets()
		{
			ClearBuckets();
			for (var i = 0; i < _entries.Count; i++)
				InsertIntoBucket(i, _entries[i].Position);
		}

		public bool TryGetIndex(Entity entity, out int index)
			=> _indexByEntity.TryGetValue(entity, out index);

		public ref ColliderEntry GetEntry(int index)
			=> ref System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_entries)[index];

		public void UpdateEntry(Entity entity, Vector2d position, Vector2d heading, Fixed64 speed)
		{
			if (!_indexByEntity.TryGetValue(entity, out var index)) return;

			ref var entry = ref GetEntry(index);
			entry.Position = position;
			entry.Heading = heading;
			entry.Speed = speed;
		}

		public void QueryNeighbors(Vector2d position, Fixed64 queryRadius, List<int> results)
		{
			results.Clear();
			if (_entries.Count == 0) return;

			var minCx = CellCoord(position.X - queryRadius);
			var maxCx = CellCoord(position.X + queryRadius);
			var minCy = CellCoord(position.Y - queryRadius);
			var maxCy = CellCoord(position.Y + queryRadius);

			for (var cy = minCy; cy <= maxCy; cy++)
			for (var cx = minCx; cx <= maxCx; cx++)
			{
				if (!_buckets.TryGetValue(PackCell(cx, cy), out var bucket)) continue;

				for (var i = 0; i < bucket.Count; i++)
					results.Add(bucket[i]);
			}
		}

		private void ClearBuckets()
		{
			for (var i = 0; i < _activeBuckets.Count; i++)
			{
				var bucket = _activeBuckets[i];
				bucket.Clear();
				_bucketPool.Push(bucket);
			}

			_activeBuckets.Clear();
			_buckets.Clear();
		}

		private void InsertIntoBucket(int index, Vector2d position)
		{
			var key = PackCell(CellCoord(position.X), CellCoord(position.Y));
			if (!_buckets.TryGetValue(key, out var bucket))
			{
				bucket = _bucketPool.Count > 0 ? _bucketPool.Pop() : [];
				_buckets.Add(key, bucket);
				_activeBuckets.Add(bucket);
			}

			bucket.Add(index);
		}

		private static int CellCoord(Fixed64 value)
			=> (int)FixedMath.Floor(value / _cellSize);

		private static long PackCell(int x, int y)
			=> (uint)x | (long)y << 32;

		private struct CollectCollidersForEach(GameWorld gameWorld, List<ColliderEntry> entries)
			: IForEachWithEntity<TransformComponent, CollisionComponent>
		{
			public int MaxRadius;

			public void Update(Entity entity, ref TransformComponent transform, ref CollisionComponent collision)
			{
				if (!collision.EnableCollision) return;

				var radius = Math.Max(0, collision.Radius);
				if (radius > MaxRadius) MaxRadius = radius;

				var hasVelocity = entity.TryGet<VelocityComponent>(out var velocity);
				var activePassage = entity.TryGet<NavigationMaskComponent>(out var nav)
					? nav.ActivePassage
					: PassageMask.Ground;
				var collisionLayer = entity.TryGet<SpatialLayerComponent>(out var layerComp)
					? layerComp.CollisionLayer
					: SpatialLayer.Ground;
				var heading = hasVelocity
					? new Vector2d(FixedMath.Cos(transform.Rotation), FixedMath.Sin(transform.Rotation))
					: Vector2d.Zero;
				var stableId = gameWorld.TryGetStableId(entity, out var resolved)
					? resolved
					: StableEntityId.None;

				entries.Add(new ColliderEntry
				{
					Entity = entity,
					StableId = stableId,
					Position = transform.Position,
					Heading = heading,
					Speed = hasVelocity ? velocity.Velocity : Fixed64.Zero,
					Radius = radius,
					ActivePassage = activePassage,
					CollisionLayer = collisionLayer,
					IsMovable = hasVelocity && !entity.Has<BuildingComponent>(),
				});
			}
		}
	}
}
