using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Blueprints;

namespace EdgeOfPlain.Content.Base.Vision;

public sealed class VisionTraitBinder : ITraitBinder<VisionTrait>
{
	public void Contribute(EntityDef entityDef, VisionTrait traitDef, EntityBlueprintBuilder components)
	{
		components.Add(new VisionComponent { Range = traitDef.Range });
	}
}
