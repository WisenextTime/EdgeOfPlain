using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Definitions.Traits;
using EdgeOfPlain.Core.Game.Blueprints;

namespace EdgeOfPlain.Core.Content.TraitBinders;

public sealed class BuildingTraitBinder : ITraitBinder<BuildingTrait>
{
	public void Contribute(EntityDef entityDef, BuildingTrait traitDef, EntityBlueprintBuilder components)
	{
		components.Add(new BuildingComponent
		{
			Construction = traitDef.Construction,
			Collision = traitDef.Collision,
		});
	}
}