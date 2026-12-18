using EdgeOfPlain.Core.Content.TraitBinders;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using FixedMathSharp;

namespace EdgeOfPlain.Tests;

internal static class TestBlueprints
{
	public static void Reset()
	{
		ContentStore.Reset();
		BlueprintManager.Reset();
	}

	public static void ResetAndSeal()
	{
		Reset();
		BlueprintManager.StageBinder(new MovementTraitBinder(), "test");
		BlueprintManager.StageBinder(new BuildingTraitBinder(), "test");
		BlueprintManager.StageBinder(new TurretsTraitBinder(), "test");
		BlueprintManager.Seal();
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
