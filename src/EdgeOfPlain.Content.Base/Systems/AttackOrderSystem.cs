using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Systems;

public sealed class AttackOrderSystem : IFrameSystem
{
	private const int RepathIntervalTicks = 5;

	private static readonly QueryDescription _orderQuery =
		new QueryDescription().WithAll<TransformComponent, OwnerComponent, CombatOrderComponent>();

	private readonly List<(Entity Entity, StableEntityId StableId)> _ordered = [];

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		var world = gameWorld.World;
		if (world.CountEntities(in _orderQuery) == 0) return;

		_ordered.Clear();
		var collect = new CollectOrdersForEach(gameWorld, _ordered);
		world.InlineEntityQuery<CollectOrdersForEach, TransformComponent, CombatOrderComponent>(
			in _orderQuery, ref collect);
		if (_ordered.Count == 0) return;

		_ordered.Sort(static (left, right) => left.StableId.CompareTo(right.StableId));

		var fog = gameWorld.TryGetService<FogOfWarService>(out var foundFog) && foundFog.Enabled
			? foundFog
			: null;
		var hierarchy = TurretHierarchy.GetOrCreate(gameWorld);

		for (var i = 0; i < _ordered.Count; i++)
		{
			var entity = _ordered[i].Entity;
			if (!world.IsAlive(entity)) continue;

			ref var order = ref entity.Get<CombatOrderComponent>();
			if (order.Kind != CombatOrderKind.AttackUnit) continue;

			if (entity.TryGet<HealthComponent>(out var selfHealth) && selfHealth.Health <= 0)
			{
				CancelOrder(gameWorld, entity, ref order);
				continue;
			}

			ref readonly var owner = ref entity.Get<OwnerComponent>();
			if (!order.TargetUnit.IsValid ||
			    !gameWorld.Units.TryResolve(world, order.TargetUnit, out var targetEntity) ||
			    !targetEntity.IsAlive() ||
			    !targetEntity.TryGet<TransformComponent>(out var targetTransform) ||
			    !targetEntity.TryGet<HealthComponent>(out var targetHealth) ||
			    !targetEntity.TryGet<OwnerComponent>(out var targetOwner) ||
			    targetHealth.Health <= 0 ||
			    gameWorld.Players.AreAllies(owner.PlayerId, targetOwner.PlayerId) ||
			    fog is not null && !fog.IsUnitVisibleTo(gameWorld, owner.PlayerId, targetEntity))
			{
				CancelOrder(gameWorld, entity, ref order);
				continue;
			}

			var handle = new EntityHandle(entity);
			var targetRadius = targetEntity.TryGet<CollisionComponent>(out var targetCollision)
				? (Fixed64)Math.Max(0, targetCollision.Radius)
				: Fixed64.Zero;
			var targetLayer = targetEntity.TryGet<SpatialLayerComponent>(out var layerComp)
				? layerComp.CurrentLayer
				: SpatialLayer.Ground;

			if (!HasAnyEngagingWeapon(gameWorld, hierarchy, entity, targetLayer))
			{
				CancelOrder(gameWorld, entity, ref order);
				continue;
			}

			if (IsTargetInAnyWeaponRange(gameWorld, hierarchy, entity, targetTransform.Position, targetRadius, targetLayer))
			{
				gameWorld.Pathfinding.ClearPath(handle);
				if (entity.TryGet<VelocityComponent>(out var velocity))
				{
					velocity.Velocity = Fixed64.Zero;
					entity.Set(velocity);
				}
				order.RepathCooldown = 0;
				continue;
			}

			if (!entity.Has<VelocityComponent>() || entity.Has<BuildingComponent>())
				continue;

			if (!gameWorld.Pathfinding.HasPath(handle) || order.RepathCooldown <= 0)
			{
				var goal = gameWorld.Pathfinding.Map.WorldToTile(targetTransform.Position);
				gameWorld.Pathfinding.ComputePath(handle, (goal.X, goal.Y), true);
				order.RepathCooldown = RepathIntervalTicks;
			}
			else
			{
				order.RepathCooldown--;
			}
		}
	}

	internal static bool HasAnyEngagingWeapon(
		GameWorld gameWorld,
		TurretHierarchy hierarchy,
		Entity host,
		SpatialLayer targetLayer)
	{
		var hostLayer = host.TryGet<SpatialLayerComponent>(out var hostLayerComp)
			? hostLayerComp.CurrentLayer
			: SpatialLayer.Ground;
		var children = hierarchy.GetChildren(gameWorld, host);
		var world = gameWorld.World;
		for (var i = 0; i < children.Count; i++)
		{
			var child = children[i];
			if (!world.IsAlive(child) ||
			    !child.TryGet<TurretAimComponent>(out var aim) ||
			    !child.TryGet<TurretWeaponComponent>(out var weapon))
				continue;

			if (aim.Range <= Fixed64.Zero || weapon.ProjectileId == ProjectileCatalog.NoneId)
				continue;
			if ((weapon.AllowedHostLayers & hostLayer) == SpatialLayer.None)
				continue;
			if ((weapon.TargetLayers & targetLayer) == SpatialLayer.None)
				continue;

			return true;
		}

		return false;
	}

	internal static bool IsTargetInAnyWeaponRange(
		GameWorld gameWorld,
		TurretHierarchy hierarchy,
		Entity host,
		Vector2d targetPosition,
		Fixed64 targetRadius,
		SpatialLayer targetLayer)
	{
		var hostLayer = host.TryGet<SpatialLayerComponent>(out var hostLayerComp)
			? hostLayerComp.CurrentLayer
			: SpatialLayer.Ground;
		var children = hierarchy.GetChildren(gameWorld, host);
		var world = gameWorld.World;
		for (var i = 0; i < children.Count; i++)
		{
			var child = children[i];
			if (!world.IsAlive(child) ||
			    !child.TryGet<TransformComponent>(out var turretTransform) ||
			    !child.TryGet<TurretAimComponent>(out var aim) ||
			    !child.TryGet<TurretWeaponComponent>(out var weapon))
				continue;

			if (aim.Range <= Fixed64.Zero || weapon.ProjectileId == ProjectileCatalog.NoneId)
				continue;
			if ((weapon.AllowedHostLayers & hostLayer) == SpatialLayer.None)
				continue;
			if ((weapon.TargetLayers & targetLayer) == SpatialLayer.None)
				continue;

			var limitRaw = (Int128)aim.Range.m_rawValue + targetRadius.m_rawValue;
			if (UnitSpatialIndex.DistanceSquaredRaw(turretTransform.Position, targetPosition) <=
			    UnitSpatialIndex.SquareAbs(limitRaw))
				return true;
		}

		return false;
	}

	internal static Fixed64 ComputeMaxWeaponRange(GameWorld gameWorld, TurretHierarchy hierarchy, Entity host)
	{
		var maxRange = Fixed64.Zero;
		var children = hierarchy.GetChildren(gameWorld, host);
		var world = gameWorld.World;
		for (var i = 0; i < children.Count; i++)
		{
			var child = children[i];
			if (!world.IsAlive(child) || !child.TryGet<TurretAimComponent>(out var aim)) continue;
			if (aim.Range > maxRange) maxRange = aim.Range;
		}

		return maxRange;
	}

	private static void CancelOrder(GameWorld gameWorld, Entity entity, ref CombatOrderComponent order)
	{
		order = default;
		gameWorld.Pathfinding.ClearPath(new EntityHandle(entity));
	}

	private struct CollectOrdersForEach(GameWorld gameWorld, List<(Entity Entity, StableEntityId StableId)> results)
		: IForEachWithEntity<TransformComponent, CombatOrderComponent>
	{
		public void Update(Entity entity, ref TransformComponent _, ref CombatOrderComponent order)
		{
			if (order.Kind == CombatOrderKind.None) return;

			var stableId = gameWorld.TryGetStableId(entity, out var resolved)
				? resolved
				: StableEntityId.None;
			results.Add((entity, stableId));
		}
	}
}
