using System;
using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Content.Base.Definitions.Turrets;

[TomlPolymorphic]
public abstract class ProjectileTraitDef;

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
}
