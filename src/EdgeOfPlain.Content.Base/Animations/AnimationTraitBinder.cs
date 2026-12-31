using System;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Game.Blueprints;
using FixedMathSharp;
using Zio;

namespace EdgeOfPlain.Content.Base.Animations;

public sealed class AnimationTraitBinder(AnimationCatalog catalog) : ITraitBinder<AnimationTrait>
{
	private readonly AnimationCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

	static AnimationTraitBinder()
	{
		EntityBlueprintBuilder.RegisterComponent<AnimationComponent>();
	}

	public void Contribute(EntityDef entityDef, AnimationTrait traitDef, EntityBlueprintBuilder components)
	{
		ArgumentNullException.ThrowIfNull(entityDef);
		ArgumentNullException.ThrowIfNull(traitDef);
		ArgumentNullException.ThrowIfNull(components);

		var texturePath = ResolveEntityResource(entityDef, entityDef.Texture);
		var animationSetId = _catalog.Register(entityDef.SafeKey, traitDef, texturePath);
		components.Add(new AnimationComponent
		{
			AnimationSetId = animationSetId,
			State = AnimationState.Idle,
			StateTime = Fixed64.Zero,
			AttackRemaining = Fixed64.Zero,
		});
	}

	private static UPath? ResolveEntityResource(EntityDef entityDef, string path)
	{
		if (string.IsNullOrWhiteSpace(path)) return null;

		try
		{
			return entityDef.ResolveResourcePath(path);
		}
		catch (InvalidOperationException)
		{
			var normalized = path.Replace('\\', '/').Trim();
			return normalized.StartsWith(FileMountTable.AssetsRoot + "/", StringComparison.Ordinal)
				? new UPath(normalized)
				: new UPath($"{FileMountTable.AssetsRoot}/base/{normalized.TrimStart('/')}");
		}
	}
}
