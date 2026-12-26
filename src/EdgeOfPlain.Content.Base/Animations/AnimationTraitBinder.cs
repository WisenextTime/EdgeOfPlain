using System;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Blueprints;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Animations;

public sealed class AnimationTraitBinder : ITraitBinder<AnimationTrait>
{
	private readonly AnimationCatalog _catalog;

	static AnimationTraitBinder()
	{
		EntityBlueprintBuilder.RegisterComponent<AnimationComponent>();
	}

	public AnimationTraitBinder(AnimationCatalog catalog)
	{
		_catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
	}

	public void Contribute(EntityDef entityDef, AnimationTrait traitDef, EntityBlueprintBuilder components)
	{
		ArgumentNullException.ThrowIfNull(entityDef);
		ArgumentNullException.ThrowIfNull(traitDef);
		ArgumentNullException.ThrowIfNull(components);

		var animationSetId = _catalog.Register(entityDef.SafeKey, traitDef);
		components.Add(new AnimationComponent
		{
			AnimationSetId = animationSetId,
			State = AnimationState.Idle,
			StateTime = Fixed64.Zero,
			AttackRemaining = Fixed64.Zero,
		});
	}
}
