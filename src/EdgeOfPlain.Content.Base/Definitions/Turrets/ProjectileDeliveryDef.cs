using System;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Serialization;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Definitions.Turrets;

[PolymorphicType]
public abstract class ProjectileDeliveryDef;

[ContentTypeName("flight")]
public class FlightDeliveryDef : ProjectileDeliveryDef
{
	public Fixed64 Speed
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 TurnSpeed
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 Lifetime
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 HitRadius
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public bool ExplodeOnExpire { get; set; }

	public bool CollideAlongPath { get; set; } = true;
}

[ContentTypeName("instant")]
public class InstantDeliveryDef : ProjectileDeliveryDef
{
	public Fixed64 BeamWidth
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 BeamDuration
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}
}

[ContentTypeName("arc")]
public class ArcDeliveryDef : ProjectileDeliveryDef
{
	public Fixed64 Radius
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 ArcAngle
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	} = Fixed64.Pi / (Fixed64)2;

	public int MaxTargets
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	}

	public Fixed64 EffectDuration
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}
}

[ContentTypeName("verticalMissile")]
public class VerticalMissileDeliveryDef : ProjectileDeliveryDef
{
	public Fixed64 Speed
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 LaunchSpeed
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	} = (Fixed64)16;

	public Fixed64 TurnSpeed
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 AscentDuration
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	} = (Fixed64)0.35;

	public Fixed64 DiveDistance
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	} = (Fixed64)72;

	public Fixed64 Lifetime
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	public Fixed64 HitRadius
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	} = (Fixed64)6;

	public bool ExplodeOnExpire { get; set; } = true;
}
