using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Pathfinding;

namespace EdgeOfPlain.Content.Base.Definitions.Traits;

[ContentTypeName("buildingTrait")]
public class BuildingTrait : TraitDef
{
	public Footprint Construction { get; set; }
	public Footprint Collision { get; set; }
	public SpatialLayer? OccupiedLayers { get; set; }
}
