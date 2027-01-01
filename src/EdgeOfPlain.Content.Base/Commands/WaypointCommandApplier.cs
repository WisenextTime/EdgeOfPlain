using System;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Commands;

public sealed class WaypointCommandApplier : ICommandApplier<WaypointCommand>
{
	public void Apply(GameWorld gameWorld, in WaypointCommand command)
	{
		var pathfinding = gameWorld.Pathfinding;
		var world = gameWorld.World;
		var units = gameWorld.Units;
		var fog = gameWorld.TryGetService<FogOfWarService>(out var foundFog) && foundFog.Enabled
			? foundFog
			: null;

		if (command.Type == WaypointType.Attack && command.Target is UnitTarget attackTarget)
		{
			if (!attackTarget.Unit.IsValid || !units.TryResolve(world, attackTarget.Unit, out var targetEntity))
				return;
			if (!targetEntity.IsAlive() ||
			    !targetEntity.TryGet<TransformComponent>(out var targetTransform) ||
			    !targetEntity.TryGet<HealthComponent>(out var targetHealth) ||
			    !targetEntity.TryGet<OwnerComponent>(out var targetOwner) ||
			    targetHealth.Health <= 0)
				return;

			// Never allow locking onto an enemy unit hidden inside fog of war.
			if (fog is not null && command.PlayerId >= 0 && !fog.IsUnitVisibleTo(gameWorld, command.PlayerId, targetEntity))
				return;

			var targetRadius = targetEntity.TryGet<CollisionComponent>(out var targetCollision)
				? (Fixed64)Math.Max(0, targetCollision.Radius)
				: Fixed64.Zero;
			var targetLayer = targetEntity.TryGet<SpatialLayerComponent>(out var targetLayerComp)
				? targetLayerComp.CurrentLayer
				: SpatialLayer.Ground;
			var goal = pathfinding.Map.WorldToTile(targetTransform.Position);
			var hierarchy = TurretHierarchy.GetOrCreate(gameWorld);

			foreach (var id in command.Units.Units)
			{
				if (id == attackTarget.Unit) continue;
				if (!units.TryResolve(world, id, out var entity) || !IsAliveAndCommandable(command, entity))
					continue;

				var ownerId = entity.TryGet<OwnerComponent>(out var owner) ? owner.PlayerId : OwnerComponent.Unassigned;
				if (gameWorld.Players.AreAllies(ownerId, targetOwner.PlayerId))
					continue;

				if (!AttackOrderSystem.HasAnyEngagingWeapon(gameWorld, hierarchy, entity, targetLayer))
					continue;

				SetCombatOrder(world, entity, new CombatOrderComponent
				{
					Kind = CombatOrderKind.AttackUnit,
					TargetUnit = attackTarget.Unit,
					RepathCooldown = 0,
				});

				if (!IsMovable(entity)) continue;

				var handle = new EntityHandle(entity);
				if (AttackOrderSystem.IsTargetInAnyWeaponRange(
					    gameWorld, hierarchy, entity, targetTransform.Position, targetRadius, targetLayer))
				{
					pathfinding.ClearPath(handle);
					if (entity.TryGet<VelocityComponent>(out var velocity))
					{
						velocity.Velocity = Fixed64.Zero;
						entity.Set(velocity);
					}
					continue;
				}

				pathfinding.ComputePath(handle, (goal.X, goal.Y), true);
			}

			return;
		}

		switch (command.Target)
		{
			case GroundTarget ground:
			{
				var goal = pathfinding.Map.WorldToTile(ground.Position);

				foreach (var id in command.Units.Units)
				{
					if (!units.TryResolve(world, id, out var entity) || !IsAliveAndCommandable(command, entity))
						continue;

					ClearCombatOrder(entity);
					if (IsMovable(entity))
						pathfinding.ComputePath(new EntityHandle(entity), (goal.X, goal.Y), true);
				}

				break;
			}
			case UnitTarget target when units.TryResolve(world, target.Unit, out var targetEntity):
			{
				if (!targetEntity.IsAlive() || !targetEntity.TryGet<TransformComponent>(out var targetTransform))
					break;
				if (fog is not null && command.PlayerId >= 0 && !fog.IsUnitVisibleTo(gameWorld, command.PlayerId, targetEntity))
					break;

				var goal = pathfinding.Map.WorldToTile(targetTransform.Position);

				foreach (var id in command.Units.Units)
				{
					if (!units.TryResolve(world, id, out var entity) || !IsAliveAndCommandable(command, entity))
						continue;

					ClearCombatOrder(entity);
					if (IsMovable(entity))
						pathfinding.ComputePath(new EntityHandle(entity), (goal.X, goal.Y), true);
				}

				break;
			}
		}
	}

	private static bool IsAliveAndCommandable(in WaypointCommand command, Entity entity)
	{
		if (!entity.IsAlive()) return false;
		if (entity.TryGet<HealthComponent>(out var health) && health.Health <= 0) return false;
		return command.PlayerId < 0 ||
		       entity.TryGet<OwnerComponent>(out var owner) && owner.PlayerId == command.PlayerId;
	}

	private static bool IsMovable(Entity entity)
		=> entity.Has<VelocityComponent>() && !entity.Has<BuildingComponent>();

	private static void SetCombatOrder(World world, Entity entity, in CombatOrderComponent order)
	{
		if (entity.Has<CombatOrderComponent>())
			entity.Set(order);
		else
			world.Add(entity, order);
	}

	private static void ClearCombatOrder(Entity entity)
	{
		if (entity.Has<CombatOrderComponent>())
			entity.Set<CombatOrderComponent>(default);
	}
}
