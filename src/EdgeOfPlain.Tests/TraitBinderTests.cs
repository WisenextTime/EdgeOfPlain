using System;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Mods;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class TraitBinderTests
{
	private sealed class FakeMod(string id) : Mod
	{
		public override ModInfo ModInfo { get; } = new(id, new Version(1, 0, 0));
	}

	private sealed class TestTrait : TraitDef
	{
		public int Bonus { get; init; }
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
	public void AddTraitBinderStagesUntilSeal()
	{
		var content = GameContent.CreateDefault();
		using var context = new ModContext(new FakeMod("moda"), content);
		context.AddTraitBinder(new MarkerBinder());

		Assert.Equal(1, content.Blueprints.PendingCount);
		Assert.False(content.Blueprints.IsSealed);

		content.Blueprints.Seal();

		Assert.Equal(0, content.Blueprints.PendingCount);
		Assert.Equal(1, content.Blueprints.BinderCount);
	}

	[Fact]
	public void ReturningAContextRemovesItsBinder()
	{
		var content = GameContent.CreateDefault();
		var context = new ModContext(new FakeMod("moda"), content);
		context.AddTraitBinder(new MarkerBinder());

		context.Return();

		Assert.Equal(0, content.Blueprints.PendingCount);
		content.Blueprints.Seal();
		Assert.Equal(0, content.Blueprints.BinderCount);
	}

	[Fact]
	public void DuplicateBinderNamesTheOwningMod()
	{
		var content = GameContent.CreateDefault();
		using var first = new ModContext(new FakeMod("moda"), content);
		first.AddTraitBinder(new MarkerBinder());
		using var second = new ModContext(new FakeMod("modb"), content);

		var exception = Assert.Throws<InvalidOperationException>(
			() => second.AddTraitBinder(new MarkerBinder()));

		Assert.Contains("moda", exception.Message);
	}

	[Fact]
	public void SealedRegistryRejectsTraitBinders()
	{
		var content = GameContent.CreateDefault();
		content.Blueprints.Seal();
		using var context = new ModContext(new FakeMod("moda"), content);

		Assert.Throws<InvalidOperationException>(() => context.AddTraitBinder(new MarkerBinder()));
	}

	[Fact]
	public void BinderContributionIsAppliedWhenBlueprintIsCreated()
	{
		var content = GameContent.CreateDefault();
		content.Blueprints.StageBinder(new MarkerBinder(), "test");
		content.Blueprints.Seal();
		using var world = World.Create();
		var definition = new EntityDef("marked") { Traits = [new TestTrait { Bonus = 9 }] };

		var entity = content.Blueprints.Create(world, definition);

		Assert.Equal(9, entity.Get<MarkerComponent>().Value);
	}

	[Fact]
	public void MissingBinderIsReportedWhenTheBlueprintIsBuilt()
	{
		var content = GameContent.CreateDefault();
		content.Blueprints.Seal();
		using var world = World.Create();
		var definition = new EntityDef("unbound") { Traits = [new TestTrait()] };

		Assert.Throws<InvalidOperationException>(() => content.Blueprints.Create(world, definition));
	}
}
