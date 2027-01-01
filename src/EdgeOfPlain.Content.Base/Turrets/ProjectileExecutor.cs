using System.Collections.Generic;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets;

internal static class ProjectileExecutor
{
	public static void ExecuteActions(in ProjectileActionContext context)
	{
		var actions = context.Blueprint.Actions;
		for (var i = 0; i < actions.Count; i++)
		{
			var action = actions[i];
			if ((action.Triggers & context.Trigger) != ProjectileEventTrigger.None)
				action.Execute(in context);
		}
	}

	public static void FireInstant(
		GameWorld gameWorld,
		ProjectileCatalog catalog,
		ProjectileBlueprint blueprint,
		Vector2d start,
		Fixed64 rotation,
		Fixed64 range,
		int ownerPlayerId,
		UnitId sourceUnitId,
		ProjectileTarget target,
		SpatialLayer? targetLayersOverride = null)
	{
		var instant = blueprint.InstantDelivery!;
		var effectiveRange = range > Fixed64.Zero
			? range
			: (target.IsValid ? (target.Position - start).Magnitude : (Fixed64)200);
		if (effectiveRange < Fixed64.Zero) effectiveRange = Fixed64.Zero;

		var effectiveLayers = targetLayersOverride ?? blueprint.EffectiveTargetLayers;
		var dir = new Vector2d(FixedMath.Cos(rotation), FixedMath.Sin(rotation));
		var end = start + dir * effectiveRange;

		var spatial = UnitSpatialIndex.GetOrCreate(gameWorld);
		var explicitTarget = target.Kind == ProjectileTargetKind.Unit ? target.Unit : UnitId.Invalid;
		var filter = new UnitHitFilter(
			gameWorld,
			effectiveLayers,
			ownerPlayerId,
			sourceUnitId,
			blueprint.Definition.FriendlyFire,
			explicitTargetUnit: explicitTarget);

		var hits = new List<SegmentHit>();
		var aoeBuffer = blueprint.AreaDamage is not null ? new List<SpatialUnitEntry>() : null;
		spatial.QuerySegment(start, end, instant.BeamWidth / (Fixed64)2, in filter, hits, includeTargetRadius: true);

		var beamEnd = end;
		var segmentDelta = end - start;
		var area = blueprint.AreaDamage is not null ? CombatDamage.ToAreaComponent(blueprint.AreaDamage, effectiveLayers) : default;

		if (blueprint.Pierce is null)
		{
			if (hits.Count > 0)
			{
				var hit = hits[0];
				var impactPos = start + segmentDelta * hit.ImpactT;
				beamEnd = impactPos;

				CombatDamage.ApplyDirectDamage(hit.Entry.Entity, blueprint.Definition.DirectDamage);
				ExecuteActions(new ProjectileActionContext
				{
					World = gameWorld,
					Catalog = catalog,
					Blueprint = blueprint,
					Trigger = ProjectileEventTrigger.OnHit,
					Position = impactPos,
					Rotation = rotation,
					OwnerPlayerId = ownerPlayerId,
					SourceUnitId = sourceUnitId,
					Target = target,
					DirectHitUnitId = hit.Entry.UnitId,
					FallbackRange = effectiveRange,
				});

				if (blueprint.AreaDamage is not null)
					CombatDamage.ApplyAreaDamage(
						gameWorld, spatial, impactPos, in area,
						effectiveLayers, ownerPlayerId, hit.Entry.UnitId, aoeBuffer!);

				ExecuteActions(new ProjectileActionContext
				{
					World = gameWorld,
					Catalog = catalog,
					Blueprint = blueprint,
					Trigger = ProjectileEventTrigger.OnDetonate,
					Position = impactPos,
					Rotation = rotation,
					OwnerPlayerId = ownerPlayerId,
					SourceUnitId = sourceUnitId,
					Target = target,
					DirectHitUnitId = hit.Entry.UnitId,
					FallbackRange = effectiveRange,
				});
			}
			else if (target.Kind == ProjectileTargetKind.Ground)
			{
				var toTarget = target.Position - start;
				var dist = toTarget.Magnitude;
				beamEnd = dist <= effectiveRange ? target.Position : end;

				if (blueprint.AreaDamage is not null)
					CombatDamage.ApplyAreaDamage(
						gameWorld, spatial, beamEnd, in area,
						effectiveLayers, ownerPlayerId, UnitId.Invalid, aoeBuffer!);

				ExecuteActions(new ProjectileActionContext
				{
					World = gameWorld,
					Catalog = catalog,
					Blueprint = blueprint,
					Trigger = ProjectileEventTrigger.OnDetonate,
					Position = beamEnd,
					Rotation = rotation,
					OwnerPlayerId = ownerPlayerId,
					SourceUnitId = sourceUnitId,
					Target = target,
					FallbackRange = effectiveRange,
				});
			}
		}
		else
		{
			var pierce = blueprint.Pierce;
			var maxHits = pierce.MaxHits == 0 ? int.MaxValue : pierce.MaxHits;
			var hitsDealt = 0;
			var currentDamage = blueprint.Definition.DirectDamage;
			var lastImpactPos = end;
			var lastHitUnit = UnitId.Invalid;

			for (var i = 0; i < hits.Count && hitsDealt < maxHits; i++)
			{
				var hit = hits[i];
				var impactPos = start + segmentDelta * hit.ImpactT;
				var damage = CombatDamage.ComputePierceDamage(
					blueprint.Definition.DirectDamage,
					currentDamage,
					hitsDealt,
					pierce.FalloffMode,
					pierce.DamageFalloff);

				CombatDamage.ApplyDirectDamage(hit.Entry.Entity, damage);

				if (pierce.FalloffMode == PierceFalloffMode.Multiplicative)
				{
					var next = (Fixed64)currentDamage * pierce.DamageFalloff;
					currentDamage = next <= Fixed64.Zero ? 0 : (int)FixedMath.Floor(next);
				}

				ExecuteActions(new ProjectileActionContext
				{
					World = gameWorld,
					Catalog = catalog,
					Blueprint = blueprint,
					Trigger = ProjectileEventTrigger.OnHit,
					Position = impactPos,
					Rotation = rotation,
					OwnerPlayerId = ownerPlayerId,
					SourceUnitId = sourceUnitId,
					Target = target,
					DirectHitUnitId = hit.Entry.UnitId,
					FallbackRange = effectiveRange,
				});

				if (blueprint.AreaDamage is not null)
					CombatDamage.ApplyAreaDamage(
						gameWorld, spatial, impactPos, in area,
						effectiveLayers, ownerPlayerId, hit.Entry.UnitId, aoeBuffer!);

				lastImpactPos = impactPos;
				lastHitUnit = hit.Entry.UnitId;
				hitsDealt++;
			}

			beamEnd = pierce.MaxHits > 0 && hitsDealt == maxHits ? lastImpactPos : end;
			if (hitsDealt > 0 || target.Kind == ProjectileTargetKind.Ground)
			{
				ExecuteActions(new ProjectileActionContext
				{
					World = gameWorld,
					Catalog = catalog,
					Blueprint = blueprint,
					Trigger = ProjectileEventTrigger.OnDetonate,
					Position = beamEnd,
					Rotation = rotation,
					OwnerPlayerId = ownerPlayerId,
					SourceUnitId = sourceUnitId,
					Target = target,
					DirectHitUnitId = lastHitUnit,
					FallbackRange = effectiveRange,
				});
			}
		}

		blueprint.CreateBeamEffect(gameWorld.World, start, beamEnd, gameWorld.AllocateSimulationId());
	}

	public static void FireArc(
		GameWorld gameWorld,
		ProjectileCatalog catalog,
		ProjectileBlueprint blueprint,
		Vector2d origin,
		Fixed64 rotation,
		Fixed64 range,
		int ownerPlayerId,
		UnitId sourceUnitId,
		ProjectileTarget target,
		SpatialLayer? targetLayersOverride = null)
	{
		var arc = blueprint.ArcDelivery!;
		var effectiveRadius = arc.Radius > Fixed64.Zero ? arc.Radius : range;
		if (effectiveRadius < Fixed64.Zero) effectiveRadius = Fixed64.Zero;

		var effectiveLayers = targetLayersOverride ?? blueprint.EffectiveTargetLayers;
		var spatial = UnitSpatialIndex.GetOrCreate(gameWorld);
		var explicitTarget = target.Kind == ProjectileTargetKind.Unit ? target.Unit : UnitId.Invalid;
		var filter = new UnitHitFilter(
			gameWorld,
			effectiveLayers,
			ownerPlayerId,
			sourceUnitId,
			blueprint.Definition.FriendlyFire,
			explicitTargetUnit: explicitTarget);

		var candidates = new List<SpatialUnitEntry>();
		spatial.QueryCircle(origin, effectiveRadius, in filter, candidates, includeTargetRadius: true);

		var matched = new List<SpatialUnitEntry>(candidates.Count);
		var isFullCircle = arc.ArcAngle >= Fixed64.TwoPi;
		if (isFullCircle)
		{
			matched.AddRange(candidates);
		}
		else
		{
			var halfArc = arc.ArcAngle / (Fixed64)2;
			var leftAngle = AngleExtension.Normalize(rotation - halfArc);
			var rightAngle = AngleExtension.Normalize(rotation + halfArc);
			var leftEnd = origin + new Vector2d(FixedMath.Cos(leftAngle), FixedMath.Sin(leftAngle)) * effectiveRadius;
			var rightEnd = origin + new Vector2d(FixedMath.Cos(rightAngle), FixedMath.Sin(rightAngle)) * effectiveRadius;

			for (var i = 0; i < candidates.Count; i++)
			{
				var entry = candidates[i];
				var deltaPos = entry.Position - origin;
				var distSq = UnitSpatialIndex.DistanceSquaredRaw(origin, entry.Position);
				var targetRadiusSq = UnitSpatialIndex.SquareAbs(entry.Radius.m_rawValue);

				var hit = distSq <= targetRadiusSq;
				if (!hit)
				{
					var angleToEntry = FixedMath.Atan2(deltaPos.Y, deltaPos.X);
					if (FixedMath.Abs(AngleExtension.ShortestDelta(rotation, angleToEntry)) <= halfArc)
					{
						hit = true;
					}
					else if (UnitSpatialIndex.TryIntersectSegment(origin, leftEnd, entry.Position, entry.Radius.m_rawValue, out _, out _) ||
					         UnitSpatialIndex.TryIntersectSegment(origin, rightEnd, entry.Position, entry.Radius.m_rawValue, out _, out _))
					{
						hit = true;
					}
				}

				if (hit) matched.Add(entry);
			}
		}

		if (arc.MaxTargets > 0 && matched.Count > arc.MaxTargets)
		{
			matched.Sort((left, right) =>
			{
				var dl = UnitSpatialIndex.DistanceSquaredRaw(origin, left.Position);
				var dr = UnitSpatialIndex.DistanceSquaredRaw(origin, right.Position);
				var cmp = dl.CompareTo(dr);
				return cmp != 0 ? cmp : left.StableId.CompareTo(right.StableId);
			});
			matched.RemoveRange(arc.MaxTargets, matched.Count - arc.MaxTargets);
		}
		else
		{
			matched.Sort(static (left, right) => left.StableId.CompareTo(right.StableId));
		}

		var aoeBuffer = blueprint.AreaDamage is not null ? new List<SpatialUnitEntry>() : null;
		var area = blueprint.AreaDamage is not null ? CombatDamage.ToAreaComponent(blueprint.AreaDamage, effectiveLayers) : default;

		for (var i = 0; i < matched.Count; i++)
		{
			var entry = matched[i];
			CombatDamage.ApplyDirectDamage(entry.Entity, blueprint.Definition.DirectDamage);
			ExecuteActions(new ProjectileActionContext
			{
				World = gameWorld,
				Catalog = catalog,
				Blueprint = blueprint,
				Trigger = ProjectileEventTrigger.OnHit,
				Position = entry.Position,
				Rotation = rotation,
				OwnerPlayerId = ownerPlayerId,
				SourceUnitId = sourceUnitId,
				Target = target,
				DirectHitUnitId = entry.UnitId,
				FallbackRange = effectiveRadius,
			});

			if (blueprint.AreaDamage is not null)
				CombatDamage.ApplyAreaDamage(
					gameWorld, spatial, entry.Position, in area,
					effectiveLayers, ownerPlayerId, entry.UnitId, aoeBuffer!);
		}

		ExecuteActions(new ProjectileActionContext
		{
			World = gameWorld,
			Catalog = catalog,
			Blueprint = blueprint,
			Trigger = ProjectileEventTrigger.OnDetonate,
			Position = origin,
			Rotation = rotation,
			OwnerPlayerId = ownerPlayerId,
			SourceUnitId = sourceUnitId,
			Target = target,
			FallbackRange = effectiveRadius,
		});

		blueprint.CreateArcEffect(gameWorld.World, origin, rotation, effectiveRadius, gameWorld.AllocateSimulationId());
	}
}
