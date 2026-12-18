using System;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Components;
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
		TestBlueprints.Reset();
		using var context = new ModContext(new FakeMod("moda"));
		context.AddTraitBinder(new MarkerBinder());

		Assert.Equal(1, BlueprintManager.PendingCount);
		Assert.False(BlueprintManager.IsSealed);

		BlueprintManager.Seal();

		Assert.Equal(0, BlueprintManager.PendingCount);
		Assert.Equal(1, BlueprintManager.BinderCount);
	}

	[Fact]
	public void ReturningAContextRemovesItsBinder()
	{
		TestBlueprints.Reset();
		var context = new ModContext(new FakeMod("moda"));
		context.AddTraitBinder(new MarkerBinder());

		context.Return();

		Assert.Equal(0, BlueprintManager.PendingCount);
		BlueprintManager.Seal();
		Assert.Equal(0, BlueprintManager.BinderCount);
	}

	[Fact]
	public void DuplicateBinderNamesTheOwningMod()
	{
		TestBlueprints.Reset();
		using var first = new ModContext(new FakeMod("moda"));
		first.AddTraitBinder(new MarkerBinder());
		using var second = new ModContext(new FakeMod("modb"));

		var exception = Assert.Throws<InvalidOperationException>(
			() => second.AddTraitBinder(new MarkerBinder()));

		Assert.Contains("moda", exception.Message);
	}

	[Fact]
	public void SealedRegistryRejectsTraitBinders()
	{
		TestBlueprints.Reset();
		BlueprintManager.Seal();
		using var context = new ModContext(new FakeMod("moda"));

		Assert.Throws<InvalidOperationException>(() => context.AddTraitBinder(new MarkerBinder()));
	}

	[Fact]
	public void BinderContributionIsAppliedWhenBlueprintIsCreated()
	{
		TestBlueprints.Reset();
		BlueprintManager.StageBinder(new MarkerBinder(), "test");
		BlueprintManager.Seal();
		using var world = World.Create();
		var definition = new EntityDef("marked") { Traits = [new TestTrait { Bonus = 9 }] };

		var entity = BlueprintManager.Create(world, definition);

		Assert.Equal(9, entity.Get<MarkerComponent>().Value);
	}

	[Fact]
	public void MissingBinderIsReportedWhenTheBlueprintIsBuilt()
	{
		TestBlueprints.Reset();
		BlueprintManager.Seal();
		using var world = World.Create();
		var definition = new EntityDef("unbound") { Traits = [new TestTrait()] };

		Assert.Throws<InvalidOperationException>(() => BlueprintManager.Create(world, definition));
	}
}
