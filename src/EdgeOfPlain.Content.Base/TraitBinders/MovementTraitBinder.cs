using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Core.Game.Blueprints;

namespace EdgeOfPlain.Content.Base.TraitBinders;

public sealed class MovementTraitBinder : ITraitBinder<MovementTrait>
{
	public void Contribute(EntityDef entityDef, MovementTrait traitDef, EntityBlueprintBuilder components)
	{
		components.Add(new VelocityComponent
		{
			MaxVelocity = traitDef.MaxVelocity,
			Acceleration = traitDef.Acceleration,
			RotationalVelocity = traitDef.RotationalVelocity,
			AlignBeforeTurn = traitDef.AlignBeforeTurn,
		});
	}
}