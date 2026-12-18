using System;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Content.TraitBinders;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Mods;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class BlueprintManagerTests
{
	[Fact]
	public void BaseAndMovementTraitComponentsReachTheEntity()
	{
		TestBlueprints.ResetAndSeal();
		using var world = World.Create();

		var definition = TestBlueprints.Unit("unit", maxHealth: 30);
		definition.InitHealth = (Fixed64)0.5;
		var entity = BlueprintManager.Create(world, definition);

		Assert.Equal(30, entity.Get<HealthComponent>().MaxHealth);
		Assert.Equal(15, entity.Get<HealthComponent>().Health);
		Assert.True(entity.Has<TransformComponent>());
		Assert.True(entity.Has<OwnerComponent>());
		Assert.True(entity.Has<MoveTypeComponent>());
		Assert.True(entity.Has<CollisionComponent>());
		Assert.Equal((Fixed64)60, entity.Get<VelocityComponent>().MaxVelocity);
		Assert.False(entity.Has<BuildingComponent>());
	}

	[Fact]
	public void BuildingTraitAddsItsOwnComponents()
	{
		TestBlueprints.Reset();
		BlueprintManager.StageBinder(new BuildingTraitBinder(), "test");
		BlueprintManager.Seal();
		using var world = World.Create();

		var definition = TestBlueprints.Building("tower", collision: new Footprint(1, 2, 3, 4));
		var entity = BlueprintManager.Create(world, definition);

		Assert.True(entity.Has<BuildingComponent>());
		Assert.Equal(new Footprint(1, 2, 3, 4), entity.Get<BuildingComponent>().Collision);
		Assert.False(entity.Has<VelocityComponent>());
	}

	[Fact]
	public void BinderFactoryReceivesTheEntityDefinition()
	{
		TestBlueprints.Reset();
		BlueprintManager.StageBinder(new HealthMarkerBinder(), "test");
		BlueprintManager.Seal();
		using var world = World.Create();

		var entity = BlueprintManager.Create(world,
			new EntityDef("factory") { MaxHealth = 77, Traits = [new TestTrait()] });

		Assert.Equal(77, entity.Get<HealthMarkerComponent>().Value);
	}

	[Fact]
	public void UnknownTraitFailsWithTheDefinitionAndTraitNames()
	{
		TestBlueprints.Reset();
		BlueprintManager.Seal();
		using var world = World.Create();
		var definition = TestBlueprints.Building("tower");

		var exception = Assert.Throws<InvalidOperationException>(
			() => BlueprintManager.Create(world, definition));

		Assert.Contains("BuildingTrait", exception.Message);
		Assert.Contains("tower", exception.Message);
	}

	[Fact]
	public void DuplicateComponentContributionsAreRejected()
	{
		TestBlueprints.Reset();
		BlueprintManager.StageBinder(new DuplicateBinder(), "test");
		BlueprintManager.Seal();
		using var world = World.Create();
		var definition = new EntityDef("dupe") { Traits = [new TestTrait()] };

		var exception = Assert.Throws<InvalidOperationException>(
			() => BlueprintManager.Create(world, definition));

		Assert.Contains("more than once", exception.Message);
	}

	[Fact]
	public void BlueprintCanBeRequestedOnlyAfterSeal()
	{
		TestBlueprints.Reset();

		Assert.Throws<InvalidOperationException>(
			() => BlueprintManager.GetBlueprint(new EntityDef("u")));
	}

	[Fact]
	public void SealPrebuildsDefinitionsAlreadyInTheContentStore()
	{
		TestBlueprints.Reset();
		BlueprintManager.StageBinder(new MovementTraitBinder(), "test");
		var definition = TestBlueprints.Unit("stored");
		definition.SourceMod = new ModInfo("test", new Version(1, 0, 0));
		ContentStore.Add(definition);

		BlueprintManager.Seal();

		Assert.True(BlueprintManager.IsSealed);
		Assert.NotNull(BlueprintManager.GetBlueprint(definition));
	}

	[Fact]
	public void SealCanBeRetriedAfterAFailedBuild()
	{
		TestBlueprints.Reset();
		var definition = TestBlueprints.Building("tower");
		definition.SourceMod = new ModInfo("test", new Version(1, 0, 0));
		ContentStore.Add(definition);

		Assert.Throws<InvalidOperationException>(() => BlueprintManager.Seal());
		Assert.False(BlueprintManager.IsSealed);

		BlueprintManager.StageBinder(new BuildingTraitBinder(), "test");
		BlueprintManager.Seal();

		Assert.True(BlueprintManager.IsSealed);
	}

	[Fact]
	public void OneDefinitionCanCreateIndependentEntities()
	{
		TestBlueprints.ResetAndSeal();
		using var world = World.Create();
		var definition = TestBlueprints.Unit("shared");

		var first = BlueprintManager.Create(world, definition);
		var second = BlueprintManager.Create(world, definition);

		Assert.NotEqual(first, second);
		Assert.Equal(2, world.Size);
	}

	private struct HealthMarkerComponent
	{
		public int Value;
	}

	private sealed class TestTrait : TraitDef;

	private sealed class HealthMarkerBinder : ITraitBinder<TestTrait>
	{
		public void Contribute(EntityDef entityDef, TestTrait traitDef, EntityBlueprintBuilder components)
			=> components.Add(definition => new HealthMarkerComponent { Value = definition.MaxHealth });
	}

	private sealed class DuplicateBinder : ITraitBinder<TestTrait>
	{
		public void Contribute(EntityDef entityDef, TestTrait traitDef, EntityBlueprintBuilder components)
		{
			components.Add(new HealthMarkerComponent());
			components.Add(new HealthMarkerComponent());
		}
	}
}
