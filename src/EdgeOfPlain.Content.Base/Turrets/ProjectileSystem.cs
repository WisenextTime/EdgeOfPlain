using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class ProjectileSystem : IFrameSystem
{
	private static readonly QueryDescription _projectileQuery =
		new QueryDescription().WithAll<TransformComponent, OwnerComponent, ProjectileComponent>();

	private readonly List<(Entity Entity, StableEntityId StableId)> _projectiles = [];
	private readonly List<SegmentHit> _hitBuffer = [];
	private readonly List<SpatialUnitEntry> _aoeBuffer = [];

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		if (delta <= Fixed64.Zero) return;
		if (!gameWorld.Content.TryGetExtension<ProjectileCatalog>(out var catalog)) return;

		var world = gameWorld.World;
		if (world.CountEntities(in _projectileQuery) == 0) return;

		_projectiles.Clear();
		var collect = new CollectProjectilesForEach(gameWorld, _projectiles);
		world.InlineEntityQuery<CollectProjectilesForEach, TransformComponent>(in _projectileQuery, ref collect);
		_projectiles.Sort(static (left, right) => left.StableId.CompareTo(right.StableId));

		var spatial = UnitSpatialIndex.GetOrCreate(gameWorld);

		for (var i = 0; i < _projectiles.Count; i++)
		{
			var entity = _projectiles[i].Entity;
			if (!world.IsAlive(entity)) continue;

			var transform = entity.Get<TransformComponent>();
			var owner = entity.Get<OwnerComponent>();
			var proj = entity.Get<ProjectileComponent>();

			if (proj.HasImpacted)
			{
				world.Destroy(entity);
				continue;
			}

			if (!catalog.TryGet(proj.ProjectileId, out var blueprint))
			{
				world.Destroy(entity);
				continue;
			}

			var hasPierce = entity.TryGet<PierceComponent>(out var pierce);
			var hasArea = entity.TryGet<AreaDamageComponent>(out var area);
			var hasVerticalMissile = entity.TryGet<VerticalMissileComponent>(out var verticalMissile);
			var isAscending = false;

			if (hasPierce) pierce.TickLockouts(delta);

			if (hasVerticalMissile)
			{
				verticalMissile.PreviousAltitude = verticalMissile.Altitude;
				isAscending = verticalMissile.AscentRemaining > Fixed64.Zero;
				if (isAscending)
				{
					var nextAscent = verticalMissile.AscentRemaining - delta;
					verticalMissile.AscentRemaining = nextAscent > Fixed64.Zero ? nextAscent : Fixed64.Zero;
					proj.Speed = verticalMissile.LaunchSpeed;

					var progress = verticalMissile.AscentDuration > Fixed64.Zero
						? FixedMath.Clamp(
							Fixed64.One - verticalMissile.AscentRemaining / verticalMissile.AscentDuration,
							Fixed64.Zero,
							Fixed64.One)
						: Fixed64.One;
					verticalMissile.Altitude = progress * ((Fixed64)2 - progress);
				}
				else
				{
					proj.Speed = verticalMissile.CruiseSpeed;
				}
			}

			var targetUnitAlive = false;
			if (proj.Target.Kind == ProjectileTargetKind.Unit &&
			    gameWorld.Units.TryResolve(world, proj.Target.Unit, out var targetEntity) &&
			    targetEntity.IsAlive() &&
			    targetEntity.TryGet<HealthComponent>(out var targetHealth) &&
			    targetHealth.Health > 0 &&
			    targetEntity.TryGet<TransformComponent>(out var targetTransform))
			{
				var targetLayer = targetEntity.TryGet<SpatialLayerComponent>(out var layerComp)
					? layerComp.CurrentLayer
					: SpatialLayer.Ground;
				if ((targetLayer & proj.TargetLayers) == SpatialLayer.None)
				{
					// Target transitioned out of hittable layers (e.g. submerged or landed); drop lock and fly straight.
					proj.Target = ProjectileTarget.None;
				}
				else
				{
					proj.Target.Position = targetTransform.Position;
					targetUnitAlive = true;
				}
			}

			if (proj.HomingDelayRemaining > Fixed64.Zero)
			{
				var nextDelay = proj.HomingDelayRemaining - delta;
				proj.HomingDelayRemaining = nextDelay > Fixed64.Zero ? nextDelay : Fixed64.Zero;
			}
			else if (proj.TurnSpeed > Fixed64.Zero && proj.Target.IsValid)
			{
				var toTarget = proj.Target.Position - transform.Position;
				if (toTarget.MagnitudeSquared > Fixed64.Zero)
				{
					var desiredAngle = FixedMath.Atan2(toTarget.Y, toTarget.X);
					transform.Rotation = AngleExtension.MoveTowardsAngle(
						transform.Rotation,
						desiredAngle,
						proj.TurnSpeed * delta);
				}
			}

			var prevPos = transform.Position;
			var dir = new Vector2d(FixedMath.Cos(transform.Rotation), FixedMath.Sin(transform.Rotation));
			var stepDist = proj.Speed * delta;
			var nextPos = prevPos + dir * stepDist;
			var segmentEnd = nextPos;
			var arrivedAtTarget = false;

			var isArrivalMode = !hasPierce &&
			                    !isAscending &&
			                    (proj.Target.Kind == ProjectileTargetKind.Ground ||
			                     (proj.Target.Kind == ProjectileTargetKind.Unit &&
			                      !targetUnitAlive &&
			                      proj.TurnSpeed > Fixed64.Zero));

			if (isArrivalMode)
			{
				var arrivalRadius = FixedMath.Max(proj.HitRadius, Fixed64.One);
				var toDest = proj.Target.Position - prevPos;
				var distSq = UnitSpatialIndex.DistanceSquaredRaw(prevPos, proj.Target.Position);
				var stepSq = UnitSpatialIndex.SquareAbs(stepDist.m_rawValue);
				var dot = (Int128)toDest.X.m_rawValue * dir.X.m_rawValue +
				          (Int128)toDest.Y.m_rawValue * dir.Y.m_rawValue;

				if ((distSq <= stepSq && dot >= 0) ||
				    UnitSpatialIndex.TryIntersectSegment(prevPos, nextPos, proj.Target.Position, arrivalRadius.m_rawValue, out _, out _))
				{
					segmentEnd = proj.Target.Position;
					arrivedAtTarget = true;
				}
			}

			var explicitTarget = proj.Target.Kind == ProjectileTargetKind.Unit ? proj.Target.Unit : UnitId.Invalid;
			var filter = new UnitHitFilter(
				gameWorld,
				proj.TargetLayers,
				owner.PlayerId,
				proj.Source,
				proj.FriendlyFire,
				explicitTargetUnit: explicitTarget);

			_hitBuffer.Clear();
			if (!isAscending)
			{
				if (proj.CollideAlongPath)
				{
					spatial.QuerySegment(prevPos, segmentEnd, proj.HitRadius, in filter, _hitBuffer, includeTargetRadius: true);
				}
				else if (targetUnitAlive && proj.Target.Kind == ProjectileTargetKind.Unit)
				{
					TestExplicitTargetOnly(gameWorld, prevPos, segmentEnd, proj, owner.PlayerId, in filter, _hitBuffer);
				}
			}

			var destroyed = false;
			var segmentDelta = segmentEnd - prevPos;

			if (!hasPierce)
			{
				if (_hitBuffer.Count > 0)
				{
					var hit = _hitBuffer[0];
					var impactPos = prevPos + segmentDelta * hit.ImpactT;
					transform.Position = impactPos;

					CombatDamage.ApplyDirectDamage(hit.Entry.Entity, proj.DirectDamage);
					ProjectileExecutor.ExecuteActions(new ProjectileActionContext
					{
						World = gameWorld,
						Catalog = catalog,
						Blueprint = blueprint,
						Trigger = ProjectileEventTrigger.OnHit,
						Position = impactPos,
						Rotation = transform.Rotation,
						OwnerPlayerId = owner.PlayerId,
						SourceUnitId = proj.Source,
						Target = proj.Target,
						DirectHitUnitId = hit.Entry.UnitId,
					});

					if (hasArea)
						CombatDamage.ApplyAreaDamage(
							gameWorld, spatial, impactPos, in area,
							proj.TargetLayers, owner.PlayerId, hit.Entry.UnitId, _aoeBuffer);

					ProjectileExecutor.ExecuteActions(new ProjectileActionContext
					{
						World = gameWorld,
						Catalog = catalog,
						Blueprint = blueprint,
						Trigger = ProjectileEventTrigger.OnDetonate,
						Position = impactPos,
						Rotation = transform.Rotation,
						OwnerPlayerId = owner.PlayerId,
						SourceUnitId = proj.Source,
						Target = proj.Target,
						DirectHitUnitId = hit.Entry.UnitId,
					});

					MarkImpacted(entity, ref transform, ref proj, hasPierce, in pierce, hasVerticalMissile, ref verticalMissile, impactPos, hit.ImpactT);
					destroyed = true;
				}
				else if (arrivedAtTarget)
				{
					transform.Position = segmentEnd;

					if (hasArea)
						CombatDamage.ApplyAreaDamage(
							gameWorld, spatial, segmentEnd, in area,
							proj.TargetLayers, owner.PlayerId, UnitId.Invalid, _aoeBuffer);

					ProjectileExecutor.ExecuteActions(new ProjectileActionContext
					{
						World = gameWorld,
						Catalog = catalog,
						Blueprint = blueprint,
						Trigger = ProjectileEventTrigger.OnDetonate,
						Position = segmentEnd,
						Rotation = transform.Rotation,
						OwnerPlayerId = owner.PlayerId,
						SourceUnitId = proj.Source,
						Target = proj.Target,
					});

					var arrivalAlpha = stepDist > Fixed64.Zero
						? (segmentEnd - prevPos).Magnitude / stepDist
						: Fixed64.Zero;
					MarkImpacted(entity, ref transform, ref proj, hasPierce, in pierce, hasVerticalMissile, ref verticalMissile, segmentEnd, arrivalAlpha);
					destroyed = true;
				}
			}
			else
			{
				for (var h = 0; h < _hitBuffer.Count && (pierce.IsUnlimited || pierce.RemainingHits > 0); h++)
				{
					var hit = _hitBuffer[h];
					if (pierce.HasHit(hit.Entry.UnitId)) continue;
					if (!hit.Entry.Entity.IsAlive() ||
					    !hit.Entry.Entity.TryGet<HealthComponent>(out var currentHealth) ||
					    currentHealth.Health <= 0)
						continue;

					var impactPos = prevPos + segmentDelta * hit.ImpactT;
					var damage = CombatDamage.ComputePierceDamage(
						proj.BaseDirectDamage,
						proj.DirectDamage,
						pierce.HitCount,
						pierce.FalloffMode,
						pierce.DamageFalloff);

					CombatDamage.ApplyDirectDamage(hit.Entry.Entity, damage);

					if (pierce.FalloffMode == PierceFalloffMode.Multiplicative)
					{
						var next = (Fixed64)proj.DirectDamage * pierce.DamageFalloff;
						proj.DirectDamage = next <= Fixed64.Zero ? 0 : (int)FixedMath.Floor(next);
					}

					pierce.RecordHit(hit.Entry.UnitId);

					if (pierce.PostHitStraightTime > Fixed64.Zero)
						proj.HomingDelayRemaining = pierce.PostHitStraightTime;

					ProjectileExecutor.ExecuteActions(new ProjectileActionContext
					{
						World = gameWorld,
						Catalog = catalog,
						Blueprint = blueprint,
						Trigger = ProjectileEventTrigger.OnHit,
						Position = impactPos,
						Rotation = transform.Rotation,
						OwnerPlayerId = owner.PlayerId,
						SourceUnitId = proj.Source,
						Target = proj.Target,
						DirectHitUnitId = hit.Entry.UnitId,
					});

					if (hasArea)
						CombatDamage.ApplyAreaDamage(
							gameWorld, spatial, impactPos, in area,
							proj.TargetLayers, owner.PlayerId, hit.Entry.UnitId, _aoeBuffer);

					if (pierce is { IsUnlimited: false, RemainingHits: 0 })
					{
						transform.Position = impactPos;
						ProjectileExecutor.ExecuteActions(new ProjectileActionContext
						{
							World = gameWorld,
							Catalog = catalog,
							Blueprint = blueprint,
							Trigger = ProjectileEventTrigger.OnDetonate,
							Position = impactPos,
							Rotation = transform.Rotation,
							OwnerPlayerId = owner.PlayerId,
							SourceUnitId = proj.Source,
							Target = proj.Target,
							DirectHitUnitId = hit.Entry.UnitId,
						});

						MarkImpacted(entity, ref transform, ref proj, hasPierce, in pierce, hasVerticalMissile, ref verticalMissile, impactPos, hit.ImpactT);
						destroyed = true;
						break;
					}
				}
			}

			if (destroyed) continue;

			transform.Position = segmentEnd;
			if (hasVerticalMissile && !isAscending)
			{
				if (verticalMissile.DiveDistance > Fixed64.Zero && proj.Target.IsValid)
				{
					var distToTarget = (proj.Target.Position - segmentEnd).Magnitude;
					verticalMissile.Altitude = distToTarget < verticalMissile.DiveDistance
						? FixedMath.Clamp(distToTarget / verticalMissile.DiveDistance, Fixed64.Zero, Fixed64.One)
						: Fixed64.One;
				}
				else
				{
					verticalMissile.Altitude = Fixed64.One;
				}
			}

			var remainingBefore = proj.RemainingLifetime;
			proj.RemainingLifetime -= delta;

			if (proj.RemainingLifetime <= Fixed64.Zero)
			{
				var expireAlpha = delta > Fixed64.Zero
					? FixedMath.Clamp(remainingBefore / delta, Fixed64.Zero, Fixed64.One)
					: Fixed64.One;
				var expirePos = prevPos + dir * (stepDist * expireAlpha);
				transform.Position = expirePos;

				if (proj.ExplodeOnExpire)
				{
					if (hasArea)
						CombatDamage.ApplyAreaDamage(
							gameWorld, spatial, expirePos, in area,
							proj.TargetLayers, owner.PlayerId, UnitId.Invalid, _aoeBuffer);

					ProjectileExecutor.ExecuteActions(new ProjectileActionContext
					{
						World = gameWorld,
						Catalog = catalog,
						Blueprint = blueprint,
						Trigger = ProjectileEventTrigger.OnDetonate,
						Position = expirePos,
						Rotation = transform.Rotation,
						OwnerPlayerId = owner.PlayerId,
						SourceUnitId = proj.Source,
						Target = proj.Target,
					});
				}

				ProjectileExecutor.ExecuteActions(new ProjectileActionContext
				{
					World = gameWorld,
					Catalog = catalog,
					Blueprint = blueprint,
					Trigger = ProjectileEventTrigger.OnExpire,
					Position = expirePos,
					Rotation = transform.Rotation,
					OwnerPlayerId = owner.PlayerId,
					SourceUnitId = proj.Source,
					Target = proj.Target,
				});

				MarkImpacted(entity, ref transform, ref proj, hasPierce, in pierce, hasVerticalMissile, ref verticalMissile, expirePos, expireAlpha);
				continue;
			}

			entity.Set(transform);
			entity.Set(proj);
			if (hasPierce) entity.Set(pierce);
			if (hasVerticalMissile) entity.Set(verticalMissile);
		}
	}

	private static void MarkImpacted(
		Entity entity,
		ref TransformComponent transform,
		ref ProjectileComponent proj,
		bool hasPierce,
		in PierceComponent pierce,
		bool hasVerticalMissile,
		ref VerticalMissileComponent verticalMissile,
		Vector2d impactPos,
		Fixed64 impactAlpha)
	{
		transform.Position = impactPos;
		proj.HasImpacted = true;
		proj.ImpactAlpha = FixedMath.Clamp(impactAlpha, Fixed64.Zero, Fixed64.One);
		entity.Set(transform);
		entity.Set(proj);
		if (hasPierce) entity.Set(pierce);
		if (hasVerticalMissile)
		{
			verticalMissile.Altitude = Fixed64.Zero;
			entity.Set(verticalMissile);
		}
	}

	private static void TestExplicitTargetOnly(
		GameWorld gameWorld,
		Vector2d start,
		Vector2d end,
		in ProjectileComponent proj,
		int ownerPlayerId,
		in UnitHitFilter filter,
		List<SegmentHit> hitBuffer)
	{
		if (!gameWorld.Units.TryResolve(gameWorld.World, proj.Target.Unit, out var targetEntity) ||
		    !targetEntity.IsAlive() ||
		    !targetEntity.TryGet<TransformComponent>(out var targetTransform) ||
		    !targetEntity.TryGet<OwnerComponent>(out var targetOwner))
			return;

		var layer = targetEntity.TryGet<SpatialLayerComponent>(out var layerComponent)
			? layerComponent.CurrentLayer
			: SpatialLayer.Ground;
		var radius = targetEntity.TryGet<CollisionComponent>(out var collision)
			? (Fixed64)Math.Max(0, collision.Radius)
			: Fixed64.Zero;

		var entry = new SpatialUnitEntry(
			targetEntity,
			proj.Target.Unit,
			StableEntityId.FromUnit(proj.Target.Unit),
			targetTransform.Position,
			radius,
			targetOwner.PlayerId,
			layer,
			collision.EnableCollision);

		if (!filter.Matches(in entry)) return;

		var hitRadiusRaw = (Int128)proj.HitRadius.m_rawValue + radius.m_rawValue;
		if (UnitSpatialIndex.TryIntersectSegment(start, end, entry.Position, hitRadiusRaw, out var impactT, out var distance))
			hitBuffer.Add(new SegmentHit(entry, impactT, distance));
	}

	private struct CollectProjectilesForEach(GameWorld gameWorld, List<(Entity Entity, StableEntityId StableId)> projectiles)
		: IForEachWithEntity<TransformComponent>
	{
		public void Update(Entity entity, ref TransformComponent _)
		{
			var stableId = gameWorld.TryGetStableId(entity, out var resolved)
				? resolved
				: StableEntityId.None;
			projectiles.Add((entity, stableId));
		}
	}
}
