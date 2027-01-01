using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets;

internal readonly struct UnitHitFilter(
	GameWorld gameWorld,
	SpatialLayer targetLayers,
	int ownerPlayerId,
	UnitId sourceUnitId,
	bool friendlyFire,
	UnitId excludeUnit = default,
	UnitId explicitTargetUnit = default,
	FogOfWarService? fogOfWar = null) : ISpatialUnitFilter
{
	public bool Matches(in SpatialUnitEntry entry)
	{
		if (excludeUnit.IsValid && entry.UnitId == excludeUnit) return false;
		if (fogOfWar is { Enabled: true } && !fogOfWar.IsUnitVisibleTo(gameWorld, ownerPlayerId, entry.Entity))
			return false;
		return CombatDamage.CanHitUnit(
			gameWorld, in entry, targetLayers, ownerPlayerId, sourceUnitId, friendlyFire, explicitTargetUnit);
	}
}

internal static class CombatDamage
{
	public static SpatialLayer ResolveShotTargetLayers(SpatialLayer allowedLayers, SpatialLayer targetLayer)
	{
		if (targetLayer == SpatialLayer.Air)
			return allowedLayers & SpatialLayer.Air;
		if (targetLayer == SpatialLayer.Underwater)
			return allowedLayers & SpatialLayer.Underwater;
		if ((targetLayer & SpatialLayer.Surface) != SpatialLayer.None)
			return allowedLayers & SpatialLayer.Surface;
		return allowedLayers;
	}

	public static bool CanHitUnit(
		GameWorld gameWorld,
		in SpatialUnitEntry entry,
		SpatialLayer targetLayers,
		int ownerPlayerId,
		UnitId sourceUnitId,
		bool friendlyFire,
		UnitId explicitTargetUnit = default)
	{
		if ((entry.Layer & targetLayers) == SpatialLayer.None) return false;
		if (sourceUnitId.IsValid && entry.UnitId == sourceUnitId) return false;
		if (!entry.Entity.IsAlive() ||
		    !entry.Entity.TryGet<HealthComponent>(out var health) ||
		    health.Health <= 0)
			return false;

		if (friendlyFire) return true;

		if (gameWorld.Players.AreHostile(ownerPlayerId, entry.OwnerPlayerId))
			return true;

		return explicitTargetUnit.IsValid &&
		       entry.UnitId == explicitTargetUnit &&
		       !gameWorld.Players.AreAllies(ownerPlayerId, entry.OwnerPlayerId);
	}

	public static bool ApplyDirectDamage(Entity target, int amount)
	{
		if (amount <= 0 || !target.IsAlive() || !target.TryGet<HealthComponent>(out var health))
			return false;
		if (health.Health <= 0) return false;

		health.Health = health.Health > amount ? health.Health - amount : 0;
		target.Set(health);
		return true;
	}

	public static int ComputePierceDamage(
		int baseDamage,
		int currentDamage,
		int hitIndex,
		PierceFalloffMode mode,
		Fixed64 falloff)
	{
		if (hitIndex <= 0)
			return mode == PierceFalloffMode.Multiplicative ? currentDamage : baseDamage;

		switch (mode)
		{
			case PierceFalloffMode.None:
				return baseDamage;
			case PierceFalloffMode.Multiplicative:
				return currentDamage;
			case PierceFalloffMode.Exponential:
			{
				var factor = Fixed64.One;
				for (var i = 0; i < hitIndex; i++)
					factor *= falloff;
				var scaled = (Fixed64)baseDamage * factor;
				return scaled <= Fixed64.Zero ? 0 : (int)FixedMath.Floor(scaled);
			}
			default:
				return currentDamage;
		}
	}

	public static void ApplyAreaDamage(
		GameWorld gameWorld,
		UnitSpatialIndex spatial,
		Vector2d center,
		in AreaDamageComponent area,
		SpatialLayer fallbackTargetLayers,
		int ownerPlayerId,
		UnitId directHitUnit,
		List<SpatialUnitEntry> buffer)
	{
		if (area.Damage <= 0 || area.Radius < Fixed64.Zero) return;

		var effectiveLayers = area.TargetLayers != SpatialLayer.None ? area.TargetLayers : fallbackTargetLayers;
		var excludeUnit = area.ExcludeDirectTarget ? directHitUnit : UnitId.Invalid;
		var filter = new UnitHitFilter(
			gameWorld,
			effectiveLayers,
			ownerPlayerId,
			sourceUnitId: UnitId.Invalid,
			area.FriendlyFire,
			excludeUnit: excludeUnit);

		spatial.QueryCircle(center, area.Radius, in filter, buffer, includeTargetRadius: true);

		for (var i = 0; i < buffer.Count; i++)
		{
			var entry = buffer[i];
			var damage = area.Damage;
			if (area.EdgeDamageRatio < Fixed64.One && area.Radius > Fixed64.Zero)
			{
				var distSq = UnitSpatialIndex.DistanceSquaredRaw(center, entry.Position);
				var centerDist = Fixed64.FromRaw((long)UnitSpatialIndex.UInt128Sqrt(distSq));
				var surfaceDist = centerDist - entry.Radius;
				if (surfaceDist < Fixed64.Zero) surfaceDist = Fixed64.Zero;

				var ratio = FixedMath.Clamp(surfaceDist / area.Radius, Fixed64.Zero, Fixed64.One);
				var multiplier = Fixed64.One - (Fixed64.One - area.EdgeDamageRatio) * ratio;
				var scaled = (Fixed64)area.Damage * multiplier;
				damage = scaled <= Fixed64.Zero ? 0 : (int)FixedMath.Floor(scaled);
			}

			ApplyDirectDamage(entry.Entity, damage);
		}
	}

	public static AreaDamageComponent ToAreaComponent(AreaDamageProjectileTrait trait, SpatialLayer fallbackTargetLayers) => new()
	{
		Damage = trait.Damage,
		Radius = trait.Radius,
		EdgeDamageRatio = trait.EdgeDamageRatio,
		TargetLayers = trait.TargetLayers ?? fallbackTargetLayers,
		FriendlyFire = trait.FriendlyFire,
		ExcludeDirectTarget = trait.ExcludeDirectTarget,
	};
}
