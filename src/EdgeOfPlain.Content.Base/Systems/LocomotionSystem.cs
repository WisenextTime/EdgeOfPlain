using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Locomotion;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Systems;

public sealed class LocomotionSystem : IFrameSystem
{
	private static readonly QueryDescription _locomotionQuery =
		new QueryDescription().WithAll<TransformComponent, SpatialLayerComponent, NavigationMaskComponent, VelocityComponent, LocomotionStateComponent>();

	private readonly List<(Entity Entity, StableEntityId StableId)> _ordered = [];

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		if (!gameWorld.Content.TryGetExtension<LocomotionCatalog>(out var catalog)) return;

		var world = gameWorld.World;
		if (world.CountEntities(in _locomotionQuery) == 0) return;

		_ordered.Clear();
		var collect = new CollectForEach(gameWorld, _ordered);
		world.InlineEntityQuery<CollectForEach, LocomotionStateComponent>(in _locomotionQuery, ref collect);
		if (_ordered.Count == 0) return;

		_ordered.Sort(static (left, right) => left.StableId.CompareTo(right.StableId));

		for (var i = 0; i < _ordered.Count; i++)
		{
			var entity = _ordered[i].Entity;
			if (!world.IsAlive(entity)) continue;

			ref readonly var transform = ref entity.Get<TransformComponent>();
			ref var layer = ref entity.Get<SpatialLayerComponent>();
			ref var nav = ref entity.Get<NavigationMaskComponent>();
			ref var velocity = ref entity.Get<VelocityComponent>();
			ref var state = ref entity.Get<LocomotionStateComponent>();

			if (!catalog.TryGet(state.ProfileId, out var profile)) continue;
			if (state.CurrentMode >= profile.Modes.Length) continue;

			var current = profile.Modes[state.CurrentMode];

			if (state.CurrentMode != state.TargetMode)
			{
				if (state.TargetMode >= profile.Modes.Length)
				{
					state.TargetMode = state.CurrentMode;
					continue;
				}

				var target = profile.Modes[state.TargetMode];
				var effectiveTargetLayer = ResolveEffectiveLayer(gameWorld, transform.Position, target);

				if (target.RequiresClearTile)
				{
					var enableCollision = entity.TryGet<CollisionComponent>(out var collision) && collision.EnableCollision;
					var radius = enableCollision ? Math.Max(0, collision.Radius) : 0;
					if (gameWorld.Pathfinding.OverlapsBlockedTile(
						    transform.Position, target.Passage, effectiveTargetLayer, radius, enableCollision))
					{
						state.TargetMode = state.CurrentMode;
						nav.CanMove = current.CanMove;
						continue;
					}
				}

				var handle = new EntityHandle(entity);
				if (!target.CanMove)
				{
					nav.CanMove = false;
					velocity.Velocity = Fixed64.Zero;
					gameWorld.Pathfinding.ClearPath(handle);
				}

				layer.Altitude = StepAltitude(layer.Altitude, target.TargetAltitude, target.AltitudeRate, delta);

				if (layer.Altitude == target.TargetAltitude)
				{
					state.CurrentMode = state.TargetMode;
					state.AutoTrackSurfaceLayer = target.AutoTrackSurfaceLayer;

					var previousCollisionLayer = layer.CollisionLayer;
					layer.CurrentLayer = effectiveTargetLayer;
					layer.CollisionLayer = effectiveTargetLayer;

					nav.ActivePassage = target.Passage;
					nav.CanMove = target.CanMove;

					velocity.MaxVelocity = target.MaxVelocity;
					velocity.Acceleration = target.Acceleration;
					velocity.RotationalVelocity = target.RotationalVelocity;
					velocity.AlignBeforeTurn = target.AlignBeforeTurn;

					if (!target.CanMove)
					{
						velocity.Velocity = Fixed64.Zero;
						gameWorld.Pathfinding.ClearPath(handle);
					}
					else
					{
						if (velocity.Velocity > target.MaxVelocity)
							velocity.Velocity = target.MaxVelocity;

						if ((target.Passage != current.Passage || effectiveTargetLayer != previousCollisionLayer) &&
						    gameWorld.Pathfinding.HasPath(handle))
						{
							gameWorld.Pathfinding.ComputePath(handle);
						}
					}
				}
			}
			else if (layer.Altitude != current.TargetAltitude)
			{
				layer.Altitude = StepAltitude(layer.Altitude, current.TargetAltitude, current.AltitudeRate, delta);
			}

			if (state.CurrentMode == state.TargetMode &&
			    state.AutoTrackSurfaceLayer &&
			    (layer.CurrentLayer & SpatialLayer.Surface) != SpatialLayer.None &&
			    (nav.ActivePassage & (PassageMask.Ground | PassageMask.Water)) == (PassageMask.Ground | PassageMask.Water))
			{
				var tile = gameWorld.Map.WorldToTile(transform.Position);
				var resolved = SpatialLayers.ResolveSurfaceLayer(
					gameWorld.Map.GetTerrainPassage(tile.X, tile.Y),
					layer.CurrentLayer);
				if (resolved != layer.CurrentLayer)
				{
					layer.CurrentLayer = resolved;
					layer.CollisionLayer = resolved;
				}
			}
		}
	}

	public static void SyncSurfaceLayerIfNeeded(GameWorld gameWorld, Entity entity, Vector2d position)
	{
		if (!entity.IsAlive()) return;
		if (!entity.TryGet<LocomotionStateComponent>(out var state) || !state.AutoTrackSurfaceLayer) return;
		if (state.CurrentMode != state.TargetMode) return;
		if (!entity.TryGet<SpatialLayerComponent>(out var layer)) return;
		if ((layer.CurrentLayer & SpatialLayer.Surface) == SpatialLayer.None) return;
		if (!entity.TryGet<NavigationMaskComponent>(out var nav)) return;
		if ((nav.ActivePassage & (PassageMask.Ground | PassageMask.Water)) != (PassageMask.Ground | PassageMask.Water))
			return;

		var tile = gameWorld.Map.WorldToTile(position);
		var resolved = SpatialLayers.ResolveSurfaceLayer(
			gameWorld.Map.GetTerrainPassage(tile.X, tile.Y),
			layer.CurrentLayer);
		if (resolved == layer.CurrentLayer) return;

		layer.CurrentLayer = resolved;
		layer.CollisionLayer = resolved;
		entity.Set(layer);
	}

	private static SpatialLayer ResolveEffectiveLayer(GameWorld gameWorld, Vector2d position, CompiledLocomotionMode mode)
	{
		if (mode.AutoTrackSurfaceLayer &&
		    (mode.Layer & SpatialLayer.Surface) != SpatialLayer.None &&
		    (mode.Passage & (PassageMask.Ground | PassageMask.Water)) == (PassageMask.Ground | PassageMask.Water))
		{
			var tile = gameWorld.Map.WorldToTile(position);
			return SpatialLayers.ResolveSurfaceLayer(gameWorld.Map.GetTerrainPassage(tile.X, tile.Y), mode.Layer);
		}

		return mode.Layer;
	}

	private static Fixed64 StepAltitude(Fixed64 current, Fixed64 target, Fixed64 rate, Fixed64 delta)
	{
		if (rate <= Fixed64.Zero || delta <= Fixed64.Zero)
			return target;

		var step = rate * delta;
		var diff = target - current;
		if (FixedMath.Abs(diff) <= step)
			return target;

		return current + (diff > Fixed64.Zero ? step : -step);
	}

	private struct CollectForEach(GameWorld gameWorld, List<(Entity Entity, StableEntityId StableId)> results)
		: IForEachWithEntity<LocomotionStateComponent>
	{
		public void Update(Entity entity, ref LocomotionStateComponent _)
		{
			var stableId = gameWorld.TryGetStableId(entity, out var resolved)
				? resolved
				: StableEntityId.None;
			results.Add((entity, stableId));
		}
	}
}
