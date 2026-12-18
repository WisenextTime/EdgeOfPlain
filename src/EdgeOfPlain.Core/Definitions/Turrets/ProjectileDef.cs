using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Worlds.Maps;

namespace EdgeOfPlain.Core.Definitions.Turrets;

public class ProjectileDef
{
	public int DirectDamage
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	}
	public string Texture { get; set; } = "";

	public PassageMask TargetMask { get; set; } = PassageMask.Ground;

	public ProjectileDeliveryDef Delivery { get; set; } = new FlightDeliveryDef();

	public List<ProjectileTraitDef> Traits { get; set; } = [];
}
