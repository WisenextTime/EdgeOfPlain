using EdgeOfPlain.Core.Framework.Mods;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Definitions;

[TomlPolymorphic]
public abstract class TraitDef;

public interface ITraitBinder<in TTrait> where TTrait : TraitDef
{
	void Contribute(EntityDef entityDef, TTrait traitDef, EntityBlueprintBuilder components);
}
