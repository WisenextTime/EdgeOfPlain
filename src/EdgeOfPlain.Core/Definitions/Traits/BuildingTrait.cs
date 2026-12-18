using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Core.Definitions.Traits;

[ContentTypeName("buildingTrait")]
public class BuildingTrait : TraitDef
{
	public Footprint Construction { get; set; }
	public Footprint Collision { get; set; }
}

public record struct Footprint(int Left, int Up, int Right, int Down);
