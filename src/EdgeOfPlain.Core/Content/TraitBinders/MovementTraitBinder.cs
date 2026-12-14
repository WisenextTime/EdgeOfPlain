using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Definitions.Traits;

namespace EdgeOfPlain.Core.Content.TraitBinders;

public sealed class MovementTraitBinder : ITraitBinder<MovementTrait>
{
	public void Contribute(EntityDef entityDef, MovementTrait traitDef)
	{
		entityDef.AddComponent(new VelocityComponent
		{
			MaxVelocity = traitDef.MaxVelocity,
			Acceleration = traitDef.Acceleration,
			RotationalVelocity = traitDef.RotationalVelocity,
			AlignBeforeTurn = traitDef.AlignBeforeTurn,
		});
	}
}
