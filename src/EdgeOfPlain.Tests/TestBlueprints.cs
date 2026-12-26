using EdgeOfPlain.Content.Base.Animations;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.TraitBinders;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
using FixedMathSharp;

namespace EdgeOfPlain.Tests;

internal static class TestBlueprints
{
	public static GameContent CreateAndSeal()
	{
		var content = GameContent.CreateDefault();
		StageAndSeal(content);
		return content;
	}

	public static void StageAndSeal(GameContent content)
	{
		content.Components.Register<VelocityComponent>();
		content.Components.Register<BuildingComponent>();
		content.Components.Register<TurretHostComponent>();
		content.Components.Register<TurretMountComponent>();
		content.Components.Register<TurretAimComponent>();
		content.Components.Register<TurretWeaponComponent>();
		content.Components.Register<ProjectileComponent>();
		content.Components.Register<PierceComponent>();
		content.Components.Register<AreaDamageComponent>();
		content.Components.Register<BeamEffectComponent>();
		content.Components.Register<ArcEffectComponent>();
		content.Components.Register<AnimationComponent>();

		var projectiles = content.GetOrAddExtension(static () => new ProjectileCatalog());
		var animations = content.GetOrAddExtension(static () => new AnimationCatalog());
		content.Blueprints.StageBinder(new MovementTraitBinder(), "test");
		content.Blueprints.StageBinder(new BuildingTraitBinder(), "test");
		content.Blueprints.StageBinder(new TurretsTraitBinder(projectiles), "test");
		content.Blueprints.StageBinder(new AnimationTraitBinder(animations), "test");
		content.Blueprints.Seal();
	}

	public static EntityDef Unit(
		string id,
		int maxHealth = 10,
		int maxVelocity = 60,
		int acceleration = 100,
		int rotationalVelocity = 10,
		bool alignBeforeTurn = false,
		PassageMask moveType = PassageMask.Ground,
		int radius = EntityDef.DefaultCollisionRadius,
		bool enableCollision = true)
		=> new(id)
		{
			MaxHealth = maxHealth,
			Texture = "unit",
			MoveType = moveType,
			Radius = radius,
			EnableCollision = enableCollision,
			Traits =
			[
				new MovementTrait()
				{
					MaxVelocity = (Fixed64)maxVelocity,
					Acceleration = (Fixed64)acceleration,
					RotationalVelocity = (Fixed64)rotationalVelocity,
					AlignBeforeTurn = alignBeforeTurn,
				},
			],
		};

	public static EntityDef Building(
		string id,
		int maxHealth = 100,
		Footprint? construction = null,
		Footprint? collision = null,
		int radius = EntityDef.DefaultCollisionRadius,
		bool enableCollision = true)
		=> new(id)
		{
			MaxHealth = maxHealth,
			Texture = "building",
			Radius = radius,
			EnableCollision = enableCollision,
			Traits =
			[
				new BuildingTrait()
				{
					Construction = construction ?? default,
					Collision = collision ?? default,
				},
			],
		};
}
