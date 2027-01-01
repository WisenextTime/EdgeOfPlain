using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Animations;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class TurretAimSystem : IFrameSystem
{
	private static readonly QueryDescription _turretQuery =
		new QueryDescription().WithAll<TransformComponent, TurretMountComponent, TurretAimComponent, TurretWeaponComponent>();

	private readonly List<(Entity Entity, StableEntityId StableId)> _turrets = [];
	private readonly HashSet<Entity> _rotatedHosts = [];

	internal static bool IsHostMoving(GameWorld gameWorld, Entity parent)
	{
		if (gameWorld.Pathfinding.HasPath(new EntityHandle(parent)))
			return true;

		return parent.TryGet<VelocityComponent>(out var velocity) &&
		       velocity.Velocity > AnimationSystem.MoveVelocityThreshold;
	}

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		if (!gameWorld.Content.TryGetExtension<ProjectileCatalog>(out var catalog)) return;

		var world = gameWorld.World;
		if (world.CountEntities(in _turretQuery) == 0) return;

		_turrets.Clear();
		_rotatedHosts.Clear();
		var collect = new CollectTurretsForEach(gameWorld, _turrets);
		world.InlineEntityQuery<CollectTurretsForEach, TransformComponent>(in _turretQuery, ref collect);
		_turrets.Sort(static (left, right) => left.StableId.CompareTo(right.StableId));

		var hierarchy = TurretHierarchy.GetOrCreate(gameWorld);
		var spatial = UnitSpatialIndex.GetOrCreate(gameWorld);
		var fog = gameWorld.TryGetService<FogOfWarService>(out var foundFog) && foundFog.Enabled
			? foundFog
			: null;

		for (var i = 0; i < _turrets.Count; i++)
		{
			var turret = _turrets[i].Entity;
			if (!world.IsAlive(turret)) continue;
			if (!hierarchy.TryGetParent(gameWorld, turret, out var parent)) continue;
			if (!parent.IsAlive() ||
			    !parent.TryGet<OwnerComponent>(out var parentOwner) ||
			    !parent.TryGet<TransformComponent>(out var parentTransform))
				continue;
			if (parent.TryGet<HealthComponent>(out var parentHealth) && parentHealth.Health <= 0)
				continue;

			ref var turretTransform = ref turret.Get<TransformComponent>();
			ref var mount = ref turret.Get<TurretMountComponent>();
			ref var aim = ref turret.Get<TurretAimComponent>();
			ref readonly var weapon = ref turret.Get<TurretWeaponComponent>();

			if (weapon.ProjectileId == ProjectileCatalog.NoneId ||
			    !catalog.TryGet(weapon.ProjectileId, out var blueprint))
				continue;

			var hostLayer = parent.TryGet<SpatialLayerComponent>(out var hostLayerComp)
				? hostLayerComp.CurrentLayer
				: SpatialLayer.Ground;
			if ((weapon.AllowedHostLayers & hostLayer) == SpatialLayer.None)
			{
				aim.Target = ProjectileTarget.None;
				continue;
			}

			var targetLayers = weapon.TargetLayers;

			if (parent.TryGet<CombatOrderComponent>(out var order) &&
			    order.Kind == CombatOrderKind.AttackUnit &&
			    order.TargetUnit.IsValid &&
			    ValidateUnitTarget(gameWorld, order.TargetUnit, turretTransform.Position, aim.Range,
				    targetLayers, parentOwner.PlayerId, mount.Parent, fog, out var orderedPos))
			{
				aim.Target = ProjectileTarget.FromUnit(order.TargetUnit, orderedPos);
			}
			else if (aim.Target.Kind == ProjectileTargetKind.Unit)
			{
				if (!ValidateUnitTarget(gameWorld, aim.Target.Unit, turretTransform.Position, aim.Range,
					    targetLayers, parentOwner.PlayerId, mount.Parent, fog, out var targetPos))
				{
					aim.Target = ProjectileTarget.None;
				}
				else
				{
					aim.Target.Position = targetPos;
				}
			}

			if (!aim.Target.IsValid)
			{
				var filter = new UnitHitFilter(
					gameWorld,
					targetLayers,
					parentOwner.PlayerId,
					mount.Parent,
					friendlyFire: false,
					fogOfWar: fog);

				if (spatial.TryFindNearest(turretTransform.Position, aim.Range, in filter, out var nearest, includeTargetRadius: true))
					aim.Target = ProjectileTarget.FromUnit(nearest.UnitId, nearest.Position);
			}

			if (aim.Target.IsValid && delta > Fixed64.Zero && !blueprint.IsVerticalMissile)
			{
				var deltaPos = aim.Target.Position - turretTransform.Position;
				if (deltaPos.MagnitudeSquared > Fixed64.Zero)
				{
					var desiredWorldRot = FixedMath.Atan2(deltaPos.Y, deltaPos.X);

					if (!aim.LockToHost)
					{
						var newWorldRot = AngleExtension.MoveTowardsAngle(
							turretTransform.Rotation,
							desiredWorldRot,
							aim.TurnSpeed * delta);
						newWorldRot = AngleExtension.Normalize(newWorldRot);

						turretTransform.Rotation = newWorldRot;
						mount.LocalRotation = AngleExtension.Normalize(newWorldRot - parentTransform.Rotation);
					}
					else if (!IsHostMoving(gameWorld, parent) && _rotatedHosts.Add(parent))
					{
						var hostTurnSpeed = parent.TryGet<VelocityComponent>(out var velocity) &&
						                    velocity.RotationalVelocity > Fixed64.Zero
							? velocity.RotationalVelocity
							: aim.TurnSpeed;

						if (hostTurnSpeed > Fixed64.Zero)
						{
							var desiredHostRot = AngleExtension.Normalize(desiredWorldRot - mount.LocalRotation);
							var newHostRot = AngleExtension.Normalize(AngleExtension.MoveTowardsAngle(
								parentTransform.Rotation,
								desiredHostRot,
								hostTurnSpeed * delta));

							parentTransform.Rotation = newHostRot;
							parent.Set(parentTransform);

							if (parent.TryGet<TurretHostComponent>(out var host))
							{
								host.LastSyncedPosition = parentTransform.Position;
								host.LastSyncedRotation = newHostRot;
								parent.Set(host);
							}

							var cos = FixedMath.Cos(newHostRot);
							var sin = FixedMath.Sin(newHostRot);
							var children = hierarchy.GetChildren(gameWorld, parent);
							for (var c = 0; c < children.Count; c++)
							{
								var child = children[c];
								if (!world.IsAlive(child) ||
								    !child.Has<TurretMountComponent>() ||
								    !child.Has<TransformComponent>())
									continue;

								ref readonly var childMount = ref child.Get<TurretMountComponent>();
								ref var childTransform = ref child.Get<TransformComponent>();
								childTransform.Position =
									parentTransform.Position + childMount.Offset.Rotate(cos, sin);
								childTransform.Rotation =
									AngleExtension.Normalize(newHostRot + childMount.LocalRotation);
							}
						}
					}
				}
			}
		}
	}

	private static bool ValidateUnitTarget(
		GameWorld gameWorld,
		UnitId targetUnit,
		Vector2d origin,
		Fixed64 range,
		SpatialLayer targetLayers,
		int ownerPlayerId,
		UnitId sourceUnitId,
		FogOfWarService? fog,
		out Vector2d targetPosition)
	{
		targetPosition = default;
		if (!targetUnit.IsValid || !gameWorld.Units.TryResolve(gameWorld.World, targetUnit, out var targetEntity))
			return false;
		if (!targetEntity.IsAlive() ||
		    !targetEntity.TryGet<TransformComponent>(out var targetTransform) ||
		    !targetEntity.TryGet<HealthComponent>(out var targetHealth) ||
		    !targetEntity.TryGet<OwnerComponent>(out var targetOwner) ||
		    targetHealth.Health <= 0)
			return false;
		if (fog is not null && !fog.IsUnitVisibleTo(gameWorld, ownerPlayerId, targetEntity))
			return false;

		var layer = targetEntity.TryGet<SpatialLayerComponent>(out var layerComponent)
			? layerComponent.CurrentLayer
			: SpatialLayer.Ground;
		var radius = targetEntity.TryGet<CollisionComponent>(out var collision)
			? (Fixed64)Math.Max(0, collision.Radius)
			: Fixed64.Zero;

		var entry = new SpatialUnitEntry(
			targetEntity,
			targetUnit,
			StableEntityId.FromUnit(targetUnit),
			targetTransform.Position,
			radius,
			targetOwner.PlayerId,
			layer,
			collision.EnableCollision);

		if (!CombatDamage.CanHitUnit(gameWorld, in entry, targetLayers, ownerPlayerId, sourceUnitId, friendlyFire: false))
			return false;

		var limitRaw = (Int128)range.m_rawValue + radius.m_rawValue;
		if (UnitSpatialIndex.DistanceSquaredRaw(origin, targetTransform.Position) > UnitSpatialIndex.SquareAbs(limitRaw))
			return false;

		targetPosition = targetTransform.Position;
		return true;
	}

	private struct CollectTurretsForEach(GameWorld gameWorld, List<(Entity Entity, StableEntityId StableId)> turrets)
		: IForEachWithEntity<TransformComponent>
	{
		public void Update(Entity entity, ref TransformComponent _)
		{
			var stableId = gameWorld.TryGetStableId(entity, out var resolved)
				? resolved
				: StableEntityId.None;
			turrets.Add((entity, stableId));
		}
	}
}
