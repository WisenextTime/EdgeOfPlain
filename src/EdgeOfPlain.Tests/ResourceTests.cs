using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Definitions.Worlds;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Snapshots;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class ResourceTests
{
	[Fact]
	public void GlobalResourceChangesSettleOncePerFrame()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true };

		core.Resources.Add(7, gold, (Fixed64)4);
		core.Resources.Add(7, gold, (Fixed64)2);
		Assert.Equal(Fixed64.Zero, core.Resources.Get(7, gold));
		Assert.True(core.Resources.HasPendingChanges);

		core.Step();

		Assert.False(core.Resources.HasPendingChanges);
		Assert.Equal((Fixed64)6, core.Resources.Get(7, gold));
		Assert.True(core.TryGetPlayer(7, out var player));
		Assert.True(player.TryGetGlobalResource("gold", out var stored));
		Assert.Equal((Fixed64)6, stored);
	}

	[Fact]
	public void LocalResourceUseCreatesPlayerGlobalBucketAndOverflowsAboveLimit()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { UnitHoldLimit = (Fixed64)5 };

		world.Resources.Add(7, ore, (Fixed64)12);
		Assert.True(core.TryGetPlayer(7, out var before));
		Assert.True(before.TryGetGlobalResource("ore", out var zero));
		Assert.Equal(Fixed64.Zero, zero);

		core.Step();

		Assert.Equal((Fixed64)5, world.Resources.Get(7, ore));
		Assert.Equal((Fixed64)7, core.Resources.Get(7, new ResourceDef("ore") { IsGlobal = true }));
	}

	[Fact]
	public void DefaultUnitHasNoHoldLimit()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var wood = new ResourceDef("wood");
		Assert.Equal(Fixed64.Zero, wood.UnitHoldLimit);

		world.Resources.Add(3, wood, (Fixed64)1000);
		core.Step();

		Assert.Equal((Fixed64)1000, world.Resources.Get(3, wood));
		Assert.Equal(Fixed64.Zero, core.Resources.Get(3, new ResourceDef("wood") { IsGlobal = true }));
	}

	[Fact]
	public void NegativeResourcesClampUnlessAllowed()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var food = new ResourceDef("food");
		var debt = new ResourceDef("debt") { IsGlobal = true, CanBeNegative = true };
		var energy = new ResourceDef("energy") { IsGlobal = true };

		world.Resources.Remove(5, food, (Fixed64)3);
		core.Resources.Remove(5, debt, (Fixed64)4);
		core.Resources.Set(5, energy, (Fixed64)(-2));
		core.Step();

		Assert.Equal(Fixed64.Zero, world.Resources.Get(5, food));
		Assert.Equal(Fixed64.Zero, core.Resources.Get(5, new ResourceDef("food") { IsGlobal = true }));
		Assert.Equal((Fixed64)(-4), core.Resources.Get(5, debt));
		Assert.Equal(Fixed64.Zero, core.Resources.Get(5, energy));
	}

	[Fact]
	public void LocalResourcesAreWorldScopedWhileGlobalsAreShared()
	{
		using var core = new GameCore();
		var first = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var second = core.CreateWorld(new WorldKey(2), GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { UnitHoldLimit = (Fixed64)5 };
		var globalOre = new ResourceDef("ore") { IsGlobal = true };

		first.Resources.Add(7, ore, (Fixed64)12);
		second.Resources.Add(7, ore, (Fixed64)4);
		core.Step();

		Assert.Equal((Fixed64)5, first.Resources.Get(7, ore));
		Assert.Equal((Fixed64)4, second.Resources.Get(7, ore));
		Assert.Equal((Fixed64)7, core.Resources.Get(7, globalOre));

		core.Resources.Add(7, globalOre, (Fixed64)3);
		core.Step();
		Assert.Equal((Fixed64)10, first.Resources.GetGlobal(7, globalOre));
		Assert.Equal((Fixed64)10, second.Resources.GetGlobal(7, globalOre));
	}

	[Fact]
	public void LocalResourceRejectsGlobalDefinitionAndInvalidPlayer()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var gold = new ResourceDef("gold") { IsGlobal = true };
		var ore = new ResourceDef("ore");

		Assert.Throws<InvalidOperationException>(() => world.Resources.Get(1, gold));
		Assert.Throws<InvalidOperationException>(() => core.Resources.Get(1, ore));
		Assert.Throws<ArgumentOutOfRangeException>(() => world.Resources.Get(PlayerTable.Neutral - 1, ore));
	}

	[Fact]
	public void PlayerDataRoundTripsGlobalResources()
	{
		var data = new PlayerData { Team = 4 };
		data.SetGlobalResource("gold", (Fixed64)15);
		data.SetGlobalResource("debt", (Fixed64)(-3));

		var restored = PlayerData.Deserialize(data.Serialize());

		Assert.Equal(4, restored.Team);
		Assert.Equal((Fixed64)15, restored.GetGlobalResource("gold"));
		Assert.Equal((Fixed64)(-3), restored.GetGlobalResource("debt"));
		var clone = restored.Clone();
		clone.SetGlobalResource("gold", (Fixed64)99);
		Assert.Equal((Fixed64)15, restored.GetGlobalResource("gold"));
	}

	[Fact]
	public void PlayerDataRejectsDuplicateGlobalResourceIds()
	{
		using var stream = new MemoryStream();
		using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
		{
			writer.Write((byte)2);
			writer.Write(PlayerData.UnassignedTeam);
			writer.Write(2);
			writer.Write("gold");
			writer.Write((long)0);
			writer.Write("gold");
			writer.Write((long)0);
		}

		var bytes = stream.ToArray();
		Assert.Throws<InvalidDataException>(() => PlayerData.Deserialize(bytes));
	}

	[Fact]
	public async Task SnapshotRestoresLocalAndGlobalResources()
	{
		using var source = new GameCore();
		var world = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(2, 2)));
		var gold = new ResourceDef("gold") { IsGlobal = true };
		var ore = new ResourceDef("ore") { UnitHoldLimit = (Fixed64)5 };
		source.Resources.Add(3, gold, (Fixed64)4);
		world.Resources.Add(3, ore, (Fixed64)12);
		source.Step();
		source.Pause();

		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, TestContext.Current.CancellationToken);

		using var target = new GameCore();
		target.Pause();
		snapshot.Apply(target);
		var restored = target.GetWorld(WorldKey.Primary);

		Assert.Equal((Fixed64)4, target.Resources.Get(3, gold));
		Assert.Equal((Fixed64)7, target.Resources.Get(3, new ResourceDef("ore") { IsGlobal = true }));
		Assert.Equal((Fixed64)5, restored.Resources.Get(3, ore));
	}

	[Fact]
	public async Task SnapshotRejectsPendingResourceChanges()
	{
		using var core = new GameCore();
		core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var gold = new ResourceDef("gold") { IsGlobal = true };
		core.Resources.Add(1, gold, (Fixed64)1);
		core.Pause();

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => GameSnapshot.CaptureAsync(core, TestContext.Current.CancellationToken));
		Assert.True(core.Resources.HasPendingChanges);

		core.Resume();
		core.Step();
		Assert.False(core.Resources.HasPendingChanges);
	}
}
