using System;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Components;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class GlobalBlueprintTests
{
	private sealed class FakeMod(string id) : Mod
	{
		public override ModInfo ModInfo { get; } = new(id, new Version(1, 0, 0));
	}

	private sealed class TestTrait : TraitDef
	{
		public int Bonus { get; set; }
	}

	private struct MarkerComponent
	{
		public int Value;
	}

	private sealed class MarkerBinder : ITraitBinder<TestTrait>
	{
		public void Contribute(EntityDef entityDef, TestTrait traitDef, EntityBlueprintBuilder components)
			=> components.Add(new MarkerComponent { Value = traitDef.Bonus });
	}

	[Fact]
	public void GlobalComponentIsAppliedToEveryBlueprint()
	{
		TestBlueprints.Reset();
		using var context = new ModContext(new FakeMod("moda"));
		context.AddGlobalComponent(new MarkerComponent { Value = 7 });
		BlueprintManager.Seal();
		using var world = World.Create();

		var first = BlueprintManager.Create(world, new EntityDef("first"));
		var second = BlueprintManager.Create(world, new EntityDef("second") { MaxHealth = 99 });

		Assert.Equal(7, first.Get<MarkerComponent>().Value);
		Assert.Equal(7, second.Get<MarkerComponent>().Value);
	}

	[Fact]
	public void GlobalComponentFactoryReceivesEachDefinition()
	{
		TestBlueprints.Reset();
		using var context = new ModContext(new FakeMod("moda"));
		context.AddGlobalComponent(definition => new MarkerComponent { Value = definition.MaxHealth });
		BlueprintManager.Seal();
		using var world = World.Create();

		var first = BlueprintManager.Create(world, new EntityDef("first") { MaxHealth = 42 });
		var second = BlueprintManager.Create(world, new EntityDef("second") { MaxHealth = 13 });

		Assert.Equal(42, first.Get<MarkerComponent>().Value);
		Assert.Equal(13, second.Get<MarkerComponent>().Value);
	}

	[Fact]
	public void GlobalTraitIsAppliedToEveryBlueprint()
	{
		TestBlueprints.Reset();
		using var context = new ModContext(new FakeMod("moda"));
		context.AddTraitBinder(new MarkerBinder());
		context.AddGlobalTrait(new TestTrait { Bonus = 8 });
		BlueprintManager.Seal();
		using var world = World.Create();

		var entity = BlueprintManager.Create(world, new EntityDef("unmarked"));

		Assert.Equal(8, entity.Get<MarkerComponent>().Value);
	}

	[Fact]
	public void EntityTraitOverridesGlobalTraitOfTheSameType()
	{
		TestBlueprints.Reset();
		using var context = new ModContext(new FakeMod("moda"));
		context.AddTraitBinder(new MarkerBinder());
		context.AddGlobalTrait(new TestTrait { Bonus = 8 });
		BlueprintManager.Seal();
		using var world = World.Create();
		var definition = new EntityDef("explicit") { Traits = [new TestTrait { Bonus = 3 }] };

		var entity = BlueprintManager.Create(world, definition);

		Assert.Equal(3, entity.Get<MarkerComponent>().Value);
	}

	[Fact]
	public void ReturningAContextRemovesItsGlobalRegistrations()
	{
		TestBlueprints.Reset();
		var context = new ModContext(new FakeMod("moda"));
		context.AddGlobalComponent(new MarkerComponent { Value = 7 });
		context.AddGlobalTrait(new TestTrait { Bonus = 9 });
		context.Return();
		using var binderContext = new ModContext(new FakeMod("modb"));
		binderContext.AddTraitBinder(new MarkerBinder());
		BlueprintManager.Seal();
		using var world = World.Create();

		var entity = BlueprintManager.Create(world, new EntityDef("plain"));

		Assert.False(entity.Has<MarkerComponent>());
	}

	[Fact]
	public void DuplicateGlobalComponentNamesTheOwningMod()
	{
		TestBlueprints.Reset();
		using var first = new ModContext(new FakeMod("moda"));
		first.AddGlobalComponent(new MarkerComponent());
		using var second = new ModContext(new FakeMod("modb"));

		var exception = Assert.Throws<InvalidOperationException>(
			() => second.AddGlobalComponent(new MarkerComponent()));

		Assert.Contains("moda", exception.Message);
	}

	[Fact]
	public void DuplicateGlobalTraitNamesTheOwningMod()
	{
		TestBlueprints.Reset();
		using var first = new ModContext(new FakeMod("moda"));
		first.AddGlobalTrait(new TestTrait());
		using var second = new ModContext(new FakeMod("modb"));

		var exception = Assert.Throws<InvalidOperationException>(
			() => second.AddGlobalTrait(new TestTrait()));

		Assert.Contains("moda", exception.Message);
	}

	[Fact]
	public void SealedManagerRejectsGlobalRegistrations()
	{
		TestBlueprints.Reset();
		BlueprintManager.Seal();
		using var context = new ModContext(new FakeMod("moda"));

		Assert.Throws<InvalidOperationException>(
			() => context.AddGlobalComponent(new MarkerComponent()));
		Assert.Throws<InvalidOperationException>(
			() => context.AddGlobalTrait(new TestTrait()));
	}

	[Fact]
	public void GlobalComponentConflictingWithTraitComponentIsRejected()
	{
		TestBlueprints.Reset();
		using var context = new ModContext(new FakeMod("moda"));
		context.AddTraitBinder(new MarkerBinder());
		context.AddGlobalComponent(new MarkerComponent { Value = 1 });
		BlueprintManager.Seal();
		using var world = World.Create();
		var definition = new EntityDef("conflict") { Traits = [new TestTrait { Bonus = 2 }] };

		var exception = Assert.Throws<InvalidOperationException>(
			() => BlueprintManager.Create(world, definition));

		Assert.Contains("more than once", exception.Message);
	}

	[Fact]
	public void GlobalTraitWithoutBinderReportsTheTraitAndEntity()
	{
		TestBlueprints.Reset();
		using var context = new ModContext(new FakeMod("moda"));
		context.AddGlobalTrait(new TestTrait { Bonus = 1 });
		BlueprintManager.Seal();
		using var world = World.Create();

		var exception = Assert.Throws<InvalidOperationException>(
			() => BlueprintManager.Create(world, new EntityDef("unbound")));

		Assert.Contains("global trait", exception.Message);
		Assert.Contains("TestTrait", exception.Message);
		Assert.Contains("unbound", exception.Message);
	}
}
