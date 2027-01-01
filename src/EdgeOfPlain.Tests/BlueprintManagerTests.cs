using System;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.TraitBinders;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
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
		var content = TestBlueprints.CreateAndSeal();
		using var world = World.Create();

		var definition = TestBlueprints.Unit("unit", maxHealth: 30);
		definition.InitHealth = (Fixed64)0.5;
		var entity = content.Blueprints.Create(world, definition);

		Assert.Equal(30, entity.Get<HealthComponent>().MaxHealth);
		Assert.Equal(15, entity.Get<HealthComponent>().Health);
		Assert.True(entity.Has<TransformComponent>());
		Assert.True(entity.Has<OwnerComponent>());
		Assert.True(entity.Has<SpatialLayerComponent>());
		Assert.True(entity.Has<NavigationMaskComponent>());
		Assert.True(entity.Has<CollisionComponent>());
		Assert.Equal((Fixed64)60, entity.Get<VelocityComponent>().MaxVelocity);
		Assert.False(entity.Has<BuildingComponent>());
	}

	[Fact]
	public void BuildingTraitAddsItsOwnComponents()
	{
		var content = GameContent.CreateDefault();
		content.Blueprints.StageBinder(new BuildingTraitBinder(), "test");
		content.Blueprints.Seal();
		using var world = World.Create();

		var definition = TestBlueprints.Building("tower", collision: new Footprint(1, 2, 3, 4));
		var entity = content.Blueprints.Create(world, definition);

		Assert.True(entity.Has<BuildingComponent>());
		Assert.Equal(new Footprint(1, 2, 3, 4), entity.Get<BuildingComponent>().Collision);
		Assert.False(entity.Has<VelocityComponent>());
	}

	[Fact]
	public void BinderFactoryReceivesTheEntityDefinition()
	{
		var content = GameContent.CreateDefault();
		content.Blueprints.StageBinder(new HealthMarkerBinder(), "test");
		content.Blueprints.Seal();
		using var world = World.Create();

		var entity = content.Blueprints.Create(world,
			new EntityDef("factory") { MaxHealth = 77, Traits = [new TestTrait()] });

		Assert.Equal(77, entity.Get<HealthMarkerComponent>().Value);
	}

	[Fact]
	public void UnknownTraitFailsWithTheDefinitionAndTraitNames()
	{
		var content = GameContent.CreateDefault();
		content.Blueprints.Seal();
		using var world = World.Create();
		var definition = TestBlueprints.Building("tower");

		var exception = Assert.Throws<InvalidOperationException>(
			() => content.Blueprints.Create(world, definition));

		Assert.Contains("BuildingTrait", exception.Message);
		Assert.Contains("tower", exception.Message);
	}

	[Fact]
	public void DuplicateComponentContributionsAreRejected()
	{
		var content = GameContent.CreateDefault();
		content.Blueprints.StageBinder(new DuplicateBinder(), "test");
		content.Blueprints.Seal();
		using var world = World.Create();
		var definition = new EntityDef("dupe") { Traits = [new TestTrait()] };

		var exception = Assert.Throws<InvalidOperationException>(
			() => content.Blueprints.Create(world, definition));

		Assert.Contains("more than once", exception.Message);
	}

	[Fact]
	public void BlueprintCanBeRequestedOnlyAfterSeal()
	{
		var content = GameContent.CreateDefault();

		Assert.Throws<InvalidOperationException>(
			() => content.Blueprints.GetBlueprint(new EntityDef("u")));
	}

	[Fact]
	public void SealPrebuildsDefinitionsAlreadyInTheContentStore()
	{
		var content = GameContent.CreateDefault();
		content.Blueprints.StageBinder(new MovementTraitBinder(), "test");
		var definition = TestBlueprints.Unit("stored");
		definition.SourceMod = new ModInfo("test", new Version(1, 0, 0));
		content.Store.Add(definition);

		content.Blueprints.Seal();

		Assert.True(content.Blueprints.IsSealed);
		Assert.NotNull(content.Blueprints.GetBlueprint(definition));
	}

	[Fact]
	public void SealCanBeRetriedAfterAFailedBuild()
	{
		var content = GameContent.CreateDefault();
		var definition = TestBlueprints.Building("tower");
		definition.SourceMod = new ModInfo("test", new Version(1, 0, 0));
		content.Store.Add(definition);

		Assert.Throws<InvalidOperationException>(() => content.Blueprints.Seal());
		Assert.False(content.Blueprints.IsSealed);

		content.Blueprints.StageBinder(new BuildingTraitBinder(), "test");
		content.Blueprints.Seal();

		Assert.True(content.Blueprints.IsSealed);
	}

	[Fact]
	public void OneDefinitionCanCreateIndependentEntities()
	{
		var content = TestBlueprints.CreateAndSeal();
		using var world = World.Create();
		var definition = TestBlueprints.Unit("shared");

		var first = content.Blueprints.Create(world, definition);
		var second = content.Blueprints.Create(world, definition);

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
