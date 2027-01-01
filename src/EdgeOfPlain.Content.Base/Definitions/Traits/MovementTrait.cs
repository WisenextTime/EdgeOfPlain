using System.Collections.Generic;
using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Definitions.Traits;

[ContentTypeName("movementTrait")]
public class MovementTrait : TraitDef
{
	[JsonRequired]
	public required Fixed64 MaxVelocity { get; set; }

	public Fixed64 Acceleration { get; set; } = Fixed64.Zero;

	[JsonRequired]
	public required Fixed64 RotationalVelocity { get; set; }

	public bool AlignBeforeTurn { get; set; }

	public PassageMask Passage { get; set; } = PassageMask.Ground;

	public SpatialLayer? DefaultLayer { get; set; }

	public bool AutoTrackSurfaceLayer { get; set; } = true;

	public string? InitialMode { get; set; }

	public List<LocomotionModeDef> Modes { get; set; } = [];
}

public class LocomotionModeDef
{
	public string Id { get; set; } = "";

	public PassageMask Passage { get; set; } = PassageMask.Ground;

	public SpatialLayer Layer { get; set; } = SpatialLayer.Ground;

	public Fixed64? TargetAltitude { get; set; }

	public Fixed64 AltitudeRate { get; set; } = Fixed64.Zero;

	public Fixed64? MaxVelocity { get; set; }

	public Fixed64? Acceleration { get; set; }

	public Fixed64? RotationalVelocity { get; set; }

	public bool? AlignBeforeTurn { get; set; }

	public bool CanMove { get; set; } = true;

	public bool RequiresClearTile { get; set; } = true;

	public bool AutoTrackSurfaceLayer { get; set; } = true;
}
