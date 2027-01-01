using System;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Serialization;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Definitions.Turrets;

[PolymorphicType]
public abstract class ProjectileTraitDef;

public enum PierceFalloffMode : byte
{
	None = 0,
	Multiplicative = 1,
	Exponential = 2,
}

[Flags]
public enum ProjectileEventTrigger : byte
{
	None = 0,
	OnHit = 1 << 0,
	OnDetonate = 1 << 1,
	OnExpire = 1 << 2,
}

[ContentTypeName("pierce")]
public class PierceProjectileTrait : ProjectileTraitDef
{
	public int MaxHits
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	} = 1;

	public Fixed64 DamageFalloff
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	} = Fixed64.One;

	public PierceFalloffMode FalloffMode { get; set; } = PierceFalloffMode.Multiplicative;

	public Fixed64 RehitCooldown
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 PostHitStraightTime
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}
}

[ContentTypeName("areaDamage")]
public class AreaDamageProjectileTrait : ProjectileTraitDef
{
	public int Damage
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	}

	public Fixed64 Radius
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 EdgeDamageRatio
	{
		get;
		set
		{
			if (value < Fixed64.Zero || value > Fixed64.One)
				throw new ArgumentOutOfRangeException(nameof(EdgeDamageRatio));
			field = value;
		}
	} = Fixed64.One;

	public bool FriendlyFire { get; set; }

	public bool ExcludeDirectTarget { get; set; }

	public SpatialLayer? TargetLayers { get; set; }
}

[ContentTypeName("split")]
public class SplitProjectileTrait : ProjectileTraitDef
{
	public ProjectileEventTrigger Trigger { get; set; } = ProjectileEventTrigger.OnDetonate;

	public int Count
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			field = value;
		}
	} = 2;

	public Fixed64 SpreadAngle
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	} = Fixed64.Pi / (Fixed64)2;

	public bool InheritTarget { get; set; }

	public ProjectileDef? Projectile { get; set; }
}
