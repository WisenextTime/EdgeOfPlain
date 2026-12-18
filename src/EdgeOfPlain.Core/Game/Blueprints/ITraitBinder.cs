using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Core.Game.Blueprints;

public interface ITraitBinder<in TTrait> where TTrait : TraitDef
{
	void Contribute(EntityDef entityDef, TTrait traitDef, EntityBlueprintBuilder components);
}
