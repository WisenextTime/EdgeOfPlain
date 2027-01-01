using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Content.Base.Definitions.Turrets;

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

	public SpatialLayer? TargetLayers { get; set; }

	public bool FriendlyFire { get; set; }

	public ProjectileDeliveryDef Delivery { get; set; } = new FlightDeliveryDef();

	public ParticleTrailDef? Trail { get; set; }

	public List<ProjectileTraitDef> Traits { get; set; } = [];
}
