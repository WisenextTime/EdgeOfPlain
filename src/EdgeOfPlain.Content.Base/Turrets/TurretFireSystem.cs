using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Animations;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class TurretFireSystem : IFrameSystem
{
	public static readonly Fixed64 AimTolerance = (Fixed64)0.05;

	private static readonly QueryDescription _turretQuery =
		new QueryDescription().WithAll<TransformComponent, TurretMountComponent, TurretAimComponent, TurretWeaponComponent>();

	private readonly List<(Entity Entity, StableEntityId StableId)> _turrets = [];

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		if (!gameWorld.Content.TryGetExtension<ProjectileCatalog>(out var catalog)) return;

		var world = gameWorld.World;
		if (world.CountEntities(in _turretQuery) == 0) return;

		_turrets.Clear();
		var collect = new CollectTurretsForEach(gameWorld, _turrets);
		world.InlineEntityQuery<CollectTurretsForEach, TransformComponent>(in _turretQuery, ref collect);
		_turrets.Sort(static (left, right) => left.StableId.CompareTo(right.StableId));

		var hierarchy = TurretHierarchy.GetOrCreate(gameWorld);

		for (var i = 0; i < _turrets.Count; i++)
		{
			var turret = _turrets[i].Entity;
			if (!world.IsAlive(turret)) continue;

			ref var weapon = ref turret.Get<TurretWeaponComponent>();
			if (delta > Fixed64.Zero && weapon.DelayRemaining > Fixed64.Zero)
			{
				var nextDelay = weapon.DelayRemaining - delta;
				weapon.DelayRemaining = nextDelay > Fixed64.Zero ? nextDelay : Fixed64.Zero;
			}

			if (!hierarchy.TryGetParent(gameWorld, turret, out var parent)) continue;
			if (!parent.IsAlive() || !parent.TryGet<OwnerComponent>(out var parentOwner)) continue;
			if (parent.TryGet<HealthComponent>(out var parentHealth) && parentHealth.Health <= 0) continue;

			if (!weapon.CanFireWhileMoving && TurretAimSystem.IsHostMoving(gameWorld, parent))
			{
				weapon.WarmupRemaining = weapon.WarmupTime;
				continue;
			}

			if (weapon.ProjectileId == ProjectileCatalog.NoneId ||
			    !catalog.TryGet(weapon.ProjectileId, out var blueprint))
				continue;

			ref readonly var turretTransform = ref turret.Get<TransformComponent>();
			ref readonly var mount = ref turret.Get<TurretMountComponent>();
			ref readonly var aim = ref turret.Get<TurretAimComponent>();

			var hostLayer = parent.TryGet<SpatialLayerComponent>(out var hostLayerComp)
				? hostLayerComp.CurrentLayer
				: SpatialLayer.Ground;
			if ((weapon.AllowedHostLayers & hostLayer) == SpatialLayer.None)
			{
				weapon.WarmupRemaining = weapon.WarmupTime;
				continue;
			}

			if (!aim.Target.IsValid || !IsTargetReady(gameWorld, turretTransform, aim, weapon.TargetLayers, blueprint, out var targetLayer))
			{
				weapon.WarmupRemaining = weapon.WarmupTime;
				continue;
			}

			if (weapon.DelayRemaining > Fixed64.Zero) continue;

			if (weapon.WarmupRemaining > Fixed64.Zero)
			{
				if (delta > Fixed64.Zero)
				{
					var nextWarmup = weapon.WarmupRemaining - delta;
					weapon.WarmupRemaining = nextWarmup > Fixed64.Zero ? nextWarmup : Fixed64.Zero;
				}

				if (weapon.WarmupRemaining > Fixed64.Zero) continue;
			}

			// Snapshot values before firing in case actions mutate/create entities in the world.
			var fireRot = turretTransform.Rotation;
			var firePos = weapon.MuzzleOffset == Vector2d.Zero
				? turretTransform.Position
				: turretTransform.Position + weapon.MuzzleOffset.Rotate(
					FixedMath.Cos(fireRot),
					FixedMath.Sin(fireRot));
			var ownerId = parentOwner.PlayerId;
			var sourceId = mount.Parent;
			var target = aim.Target;
			var range = aim.Range;
			var shotLayers = CombatDamage.ResolveShotTargetLayers(weapon.TargetLayers, targetLayer);

			weapon.DelayRemaining = weapon.DelayTime;
			weapon.WarmupRemaining = weapon.WarmupTime;

			if (blueprint.IsFlight)
			{
				blueprint.CreateFlightEntity(
					world,
					firePos,
					fireRot,
					ownerId,
					sourceId,
					target,
					gameWorld.AllocateSimulationId(),
					shotLayers);
			}
			else if (blueprint.IsVerticalMissile)
			{
				blueprint.CreateVerticalMissileEntity(
					world,
					firePos,
					fireRot,
					ownerId,
					sourceId,
					target,
					gameWorld.AllocateSimulationId(),
					shotLayers);
			}
			else if (blueprint.IsInstant)
			{
				ProjectileExecutor.FireInstant(
					gameWorld, catalog, blueprint, firePos, fireRot, range, ownerId, sourceId, target, shotLayers);
			}
			else if (blueprint.IsArc)
			{
				ProjectileExecutor.FireArc(
					gameWorld, catalog, blueprint, firePos, fireRot, range, ownerId, sourceId, target, shotLayers);
			}

			if (parent.IsAlive() &&
			    parent.TryGet<AnimationComponent>(out var anim) &&
			    gameWorld.Content.TryGetExtension<AnimationCatalog>(out var animCatalog) &&
			    animCatalog.TryGet(anim.AnimationSetId, out var animBlueprint) &&
			    animBlueprint.Attack is { } attackClip)
			{
				anim.State = AnimationState.Attack;
				anim.StateTime = Fixed64.Zero;
				anim.AttackRemaining = attackClip.Duration;
				parent.Set(anim);
			}
		}
	}

	private static bool IsTargetReady(
		GameWorld gameWorld,
		in TransformComponent turretTransform,
		in TurretAimComponent aim,
		SpatialLayer weaponTargetLayers,
		ProjectileBlueprint blueprint,
		out SpatialLayer targetLayer)
	{
		targetLayer = SpatialLayer.None;
		var targetPos = aim.Target.Position;
		var targetRadius = Fixed64.Zero;

		if (aim.Target.Kind == ProjectileTargetKind.Unit)
		{
			if (!gameWorld.Units.TryResolve(gameWorld.World, aim.Target.Unit, out var targetEntity) ||
			    !targetEntity.IsAlive() ||
			    !targetEntity.TryGet<HealthComponent>(out var health) ||
			    health.Health <= 0 ||
			    !targetEntity.TryGet<TransformComponent>(out var targetTransform))
				return false;

			targetLayer = targetEntity.TryGet<SpatialLayerComponent>(out var layerComp)
				? layerComp.CurrentLayer
				: SpatialLayer.Ground;
			if ((targetLayer & weaponTargetLayers) == SpatialLayer.None)
				return false;

			targetPos = targetTransform.Position;
			if (targetEntity.TryGet<CollisionComponent>(out var collision))
				targetRadius = (Fixed64)Math.Max(0, collision.Radius);
		}

		var limitRaw = (Int128)aim.Range.m_rawValue + targetRadius.m_rawValue;
		if (UnitSpatialIndex.DistanceSquaredRaw(turretTransform.Position, targetPos) >
		    UnitSpatialIndex.SquareAbs(limitRaw))
			return false;

		if (blueprint.IsVerticalMissile)
			return true;

		if (blueprint.IsArc && blueprint.ArcDelivery!.ArcAngle >= Fixed64.TwoPi)
			return true;

		var deltaPos = targetPos - turretTransform.Position;
		if (deltaPos.MagnitudeSquared <= Fixed64.Zero)
			return true;

		var desiredAngle = FixedMath.Atan2(deltaPos.Y, deltaPos.X);
		return FixedMath.Abs(AngleExtension.ShortestDelta(turretTransform.Rotation, desiredAngle)) <= AimTolerance;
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
