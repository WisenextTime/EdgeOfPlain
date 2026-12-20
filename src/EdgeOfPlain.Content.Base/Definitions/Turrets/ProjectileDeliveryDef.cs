using System;
using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Content.Base.Definitions.Turrets;

[TomlPolymorphic]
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
