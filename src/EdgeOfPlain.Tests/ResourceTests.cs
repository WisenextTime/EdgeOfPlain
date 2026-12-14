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
	public void LocalResourceClampsAtStorageLimitWithoutTouchingTheGlobalPool()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { StorageLimit = (Fixed64)5 };

		world.Resources.Add(7, ore, (Fixed64)12);
		Assert.False(core.TryGetPlayer(7, out _));

		core.Step();

		Assert.Equal((Fixed64)5, world.Resources.Get(7, ore));
		Assert.False(core.TryGetPlayer(7, out _));
	}

	[Fact]
	public void ReadingLocalResourcesDoesNotChangeState()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore");
		core.Pause();

		var before = GameSnapshot.ComputeStateHash(core);
		var value = world.Resources.Get(7, ore);
		var found = world.Resources.TryGet(7, ore, out var amount);

		Assert.Equal(Fixed64.Zero, value);
		Assert.False(found);
		Assert.Equal(Fixed64.Zero, amount);
		Assert.False(core.TryGetPlayer(7, out _));
		Assert.Equal(before, GameSnapshot.ComputeStateHash(core));
	}

	[Fact]
	public void QueuingGlobalResourceChangesDoesNotCreatePlayerState()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true };

		core.Resources.Add(7, gold, (Fixed64)2);
		Assert.False(core.TryGetPlayer(7, out _));

		core.Step();

		Assert.True(core.TryGetPlayer(7, out var player));
		Assert.Equal((Fixed64)2, player.GetGlobalResource("gold"));
	}

	[Fact]
	public void DefaultUnitHasNoStorageLimit()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var wood = new ResourceDef("wood");
		Assert.Equal(ResourceDef.UnlimitedStorageLimit, wood.StorageLimit);
		Assert.Equal((Fixed64)(-1), ResourceDef.UnlimitedStorageLimit);

		world.Resources.Add(3, wood, (Fixed64)1000);
		core.Step();

		Assert.Equal((Fixed64)1000, world.Resources.Get(3, wood));
		Assert.False(core.TryGetPlayer(3, out _));
	}

	[Fact]
	public void StorageLimitZeroMeansZeroCapacity()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { StorageLimit = Fixed64.Zero };
		Assert.Equal(Fixed64.Zero, ore.StorageLimit);

		world.Resources.Add(7, ore, (Fixed64)12);
		core.Step();

		Assert.Equal(Fixed64.Zero, world.Resources.Get(7, ore));
	}

	[Fact]
	public void StorageLimitCanBeChangedPerPlayerAndWorld()
	{
		using var core = new GameCore();
		var first = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var second = core.CreateWorld(new WorldKey(2), GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { StorageLimit = (Fixed64)5 };

		first.Resources.Add(7, ore, (Fixed64)12);
		first.Resources.Add(8, ore, (Fixed64)12);
		second.Resources.Add(7, ore, (Fixed64)12);
		core.Step();

		Assert.Equal((Fixed64)5, first.Resources.Get(7, ore));
		Assert.Equal((Fixed64)5, first.Resources.Get(8, ore));
		Assert.Equal((Fixed64)5, second.Resources.Get(7, ore));

		first.Resources.SetStorageLimit(7, ore, (Fixed64)20);
		first.Resources.Add(7, ore, (Fixed64)6);
		core.Step();

		Assert.Equal((Fixed64)20, first.Resources.GetStorageLimit(7, ore));
		Assert.Equal((Fixed64)5, first.Resources.GetStorageLimit(8, ore));
		Assert.Equal((Fixed64)5, second.Resources.GetStorageLimit(7, ore));
		Assert.Equal((Fixed64)11, first.Resources.Get(7, ore));
		Assert.Equal((Fixed64)5, first.Resources.Get(8, ore));
		Assert.Equal((Fixed64)5, second.Resources.Get(7, ore));
	}

	[Fact]
	public void LoweringStorageLimitClampsTheStoredAmount()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { StorageLimit = (Fixed64)20 };

		world.Resources.Add(7, ore, (Fixed64)15);
		core.Step();
		Assert.Equal((Fixed64)15, world.Resources.Get(7, ore));

		world.Resources.SetStorageLimit(7, ore, (Fixed64)3);
		core.Step();

		Assert.Equal((Fixed64)3, world.Resources.Get(7, ore));
		Assert.Equal((Fixed64)3, world.Resources.GetStorageLimit(7, ore));
	}

	[Fact]
	public void StorageLimitOverrideCanBeResetToUnlimited()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { StorageLimit = (Fixed64)5 };

		world.Resources.Add(7, ore, (Fixed64)12);
		core.Step();
		Assert.Equal((Fixed64)5, world.Resources.Get(7, ore));

		world.Resources.SetStorageLimit(7, ore, ResourceDef.UnlimitedStorageLimit);
		world.Resources.Add(7, ore, (Fixed64)100);
		core.Step();

		Assert.Equal(ResourceDef.UnlimitedStorageLimit, world.Resources.GetStorageLimit(7, ore));
		Assert.Equal((Fixed64)105, world.Resources.Get(7, ore));
	}

	[Fact]
	public void LocalStorageLimitCanBeAdded()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { StorageLimit = (Fixed64)5 };

		world.Resources.Add(7, ore, (Fixed64)12);
		core.Step();
		Assert.Equal((Fixed64)5, world.Resources.GetStorageLimit(7, ore));

		world.Resources.AddStorageLimit(7, ore, (Fixed64)10);
		world.Resources.Add(7, ore, (Fixed64)4);
		core.Step();

		Assert.Equal((Fixed64)15, world.Resources.GetStorageLimit(7, ore));
		Assert.Equal((Fixed64)9, world.Resources.Get(7, ore));
	}

	[Fact]
	public void AddingNegativeLocalStorageLimitClampsAtZero()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { StorageLimit = (Fixed64)20 };

		world.Resources.Add(7, ore, (Fixed64)15);
		core.Step();
		world.Resources.AddStorageLimit(7, ore, (Fixed64)(-10));
		core.Step();
		Assert.Equal((Fixed64)10, world.Resources.GetStorageLimit(7, ore));
		Assert.Equal((Fixed64)10, world.Resources.Get(7, ore));

		world.Resources.AddStorageLimit(7, ore, (Fixed64)(-50));
		core.Step();
		Assert.Equal(Fixed64.Zero, world.Resources.GetStorageLimit(7, ore));
		Assert.Equal(Fixed64.Zero, world.Resources.Get(7, ore));
	}

	[Fact]
	public void AddingToUnlimitedLocalStorageLimitKeepsItUnlimited()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore");

		world.Resources.Add(7, ore, (Fixed64)1000);
		world.Resources.AddStorageLimit(7, ore, (Fixed64)10);
		core.Step();

		Assert.Equal(ResourceDef.UnlimitedStorageLimit, world.Resources.GetStorageLimit(7, ore));
		Assert.Equal((Fixed64)1000, world.Resources.Get(7, ore));
	}

	[Fact]
	public void InvalidStorageLimitIsRejected()
	{
		using var core = new GameCore();
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore");

		Assert.Throws<ArgumentOutOfRangeException>(
			() => world.Resources.SetStorageLimit(7, ore, (Fixed64)(-2)));
		Assert.Throws<ArgumentOutOfRangeException>(
			() => new ResourceDef("invalid") { StorageLimit = (Fixed64)(-2) });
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
		var ore = new ResourceDef("ore") { StorageLimit = (Fixed64)5 };
		var gold = new ResourceDef("gold") { IsGlobal = true };

		first.Resources.Add(7, ore, (Fixed64)12);
		second.Resources.Add(7, ore, (Fixed64)4);
		core.Resources.Add(7, gold, (Fixed64)3);
		core.Step();

		Assert.Equal((Fixed64)5, first.Resources.Get(7, ore));
		Assert.Equal((Fixed64)4, second.Resources.Get(7, ore));
		Assert.Equal((Fixed64)3, core.Resources.Get(7, gold));

		core.Resources.Add(7, gold, (Fixed64)3);
		core.Step();
		Assert.Equal((Fixed64)6, first.Resources.GetGlobal(7, gold));
		Assert.Equal((Fixed64)6, second.Resources.GetGlobal(7, gold));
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
	public void GlobalResourceHonorsStorageLimit()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true, StorageLimit = (Fixed64)5 };

		core.Resources.Add(7, gold, (Fixed64)12);
		core.Step();

		Assert.Equal((Fixed64)5, core.Resources.Get(7, gold));
		Assert.Equal((Fixed64)5, core.Resources.GetStorageLimit(7, gold));
	}

	[Fact]
	public void GlobalStorageLimitZeroMeansZeroCapacity()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true, StorageLimit = Fixed64.Zero };

		core.Resources.Add(7, gold, (Fixed64)12);
		core.Step();

		Assert.Equal(Fixed64.Zero, core.Resources.Get(7, gold));
	}

	[Fact]
	public void GlobalStorageLimitCanBeChangedPerPlayer()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true, StorageLimit = (Fixed64)5 };

		core.Resources.Add(7, gold, (Fixed64)12);
		core.Resources.Add(8, gold, (Fixed64)12);
		core.Step();
		Assert.Equal((Fixed64)5, core.Resources.Get(7, gold));
		Assert.Equal((Fixed64)5, core.Resources.Get(8, gold));

		core.Resources.SetStorageLimit(7, gold, (Fixed64)20);
		core.Resources.Add(7, gold, (Fixed64)6);
		core.Step();

		Assert.Equal((Fixed64)20, core.Resources.GetStorageLimit(7, gold));
		Assert.Equal((Fixed64)5, core.Resources.GetStorageLimit(8, gold));
		Assert.Equal((Fixed64)11, core.Resources.Get(7, gold));
		Assert.Equal((Fixed64)5, core.Resources.Get(8, gold));
	}

	[Fact]
	public void LoweringGlobalStorageLimitClampsTheStoredAmount()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true, StorageLimit = (Fixed64)20 };

		core.Resources.Add(7, gold, (Fixed64)15);
		core.Step();
		Assert.Equal((Fixed64)15, core.Resources.Get(7, gold));

		core.Resources.SetStorageLimit(7, gold, (Fixed64)3);
		core.Step();

		Assert.Equal((Fixed64)3, core.Resources.Get(7, gold));
		Assert.Equal((Fixed64)3, core.Resources.GetStorageLimit(7, gold));
	}

	[Fact]
	public void GlobalStorageLimitCanBeResetToUnlimited()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true, StorageLimit = (Fixed64)5 };

		core.Resources.Add(7, gold, (Fixed64)12);
		core.Step();
		Assert.Equal((Fixed64)5, core.Resources.Get(7, gold));

		core.Resources.SetStorageLimit(7, gold, ResourceDef.UnlimitedStorageLimit);
		core.Resources.Add(7, gold, (Fixed64)100);
		core.Step();

		Assert.Equal(ResourceDef.UnlimitedStorageLimit, core.Resources.GetStorageLimit(7, gold));
		Assert.Equal((Fixed64)105, core.Resources.Get(7, gold));
	}

	[Fact]
	public void GlobalStorageLimitCanBeAdded()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true, StorageLimit = (Fixed64)5 };

		core.Resources.Add(7, gold, (Fixed64)12);
		core.Resources.Add(8, gold, (Fixed64)12);
		core.Step();

		core.Resources.AddStorageLimit(7, gold, (Fixed64)10);
		core.Resources.Add(7, gold, (Fixed64)4);
		core.Step();

		Assert.Equal((Fixed64)15, core.Resources.GetStorageLimit(7, gold));
		Assert.Equal((Fixed64)5, core.Resources.GetStorageLimit(8, gold));
		Assert.Equal((Fixed64)9, core.Resources.Get(7, gold));
		Assert.Equal((Fixed64)5, core.Resources.Get(8, gold));
	}

	[Fact]
	public void GlobalStorageLimitAddClampsAtZeroAndKeepsUnlimited()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true, StorageLimit = (Fixed64)20 };

		core.Resources.Add(7, gold, (Fixed64)15);
		core.Step();
		core.Resources.AddStorageLimit(7, gold, (Fixed64)(-10));
		core.Step();
		Assert.Equal((Fixed64)10, core.Resources.GetStorageLimit(7, gold));
		Assert.Equal((Fixed64)10, core.Resources.Get(7, gold));

		core.Resources.AddStorageLimit(7, gold, (Fixed64)(-50));
		core.Step();
		Assert.Equal(Fixed64.Zero, core.Resources.GetStorageLimit(7, gold));
		Assert.Equal(Fixed64.Zero, core.Resources.Get(7, gold));

		var wood = new ResourceDef("wood") { IsGlobal = true };
		core.Resources.AddStorageLimit(7, wood, (Fixed64)10);
		core.Step();
		Assert.Equal(ResourceDef.UnlimitedStorageLimit, core.Resources.GetStorageLimit(7, wood));
	}

	[Fact]
	public void GlobalStorageLimitRejectsLocalResourceAndInvalidValues()
	{
		using var core = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true };
		var ore = new ResourceDef("ore");

		Assert.Throws<InvalidOperationException>(() => core.Resources.GetStorageLimit(7, ore));
		Assert.Throws<InvalidOperationException>(() => core.Resources.SetStorageLimit(7, ore, (Fixed64)1));
		Assert.Throws<InvalidOperationException>(() => core.Resources.AddStorageLimit(7, ore, (Fixed64)1));
		Assert.Throws<ArgumentOutOfRangeException>(
			() => core.Resources.SetStorageLimit(7, gold, (Fixed64)(-2)));
	}

	[Fact]
	public async Task SnapshotRestoresGlobalStorageLimitOverrides()
	{
		using var source = new GameCore();
		var gold = new ResourceDef("gold") { IsGlobal = true, StorageLimit = (Fixed64)5 };
		source.Resources.Add(3, gold, (Fixed64)12);
		source.Step();
		source.Resources.SetStorageLimit(3, gold, (Fixed64)20);
		source.Resources.Add(3, gold, (Fixed64)6);
		source.Step();
		source.Pause();

		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, TestContext.Current.CancellationToken);

		using var target = new GameCore();
		target.Pause();
		snapshot.Apply(target);

		Assert.Equal((Fixed64)20, target.Resources.GetStorageLimit(3, gold));
		Assert.Equal((Fixed64)11, target.Resources.Get(3, gold));
	}

	[Fact]
	public void PlayerDataRoundTripsGlobalResources()
	{
		var data = new PlayerData { Team = 4 };
		data.SetGlobalResource("gold", (Fixed64)15);
		data.SetGlobalResource("debt", (Fixed64)(-3));
		data.SetGlobalStorageLimit("gold", (Fixed64)20);
		data.SetGlobalStorageLimit("debt", ResourceDef.UnlimitedStorageLimit);

		var restored = PlayerData.Deserialize(data.Serialize());

		Assert.Equal(4, restored.Team);
		Assert.Equal((Fixed64)15, restored.GetGlobalResource("gold"));
		Assert.Equal((Fixed64)(-3), restored.GetGlobalResource("debt"));
		Assert.True(restored.TryGetGlobalStorageLimit("gold", out var goldLimit));
		Assert.Equal((Fixed64)20, goldLimit);
		Assert.True(restored.TryGetGlobalStorageLimit("debt", out var debtLimit));
		Assert.Equal(ResourceDef.UnlimitedStorageLimit, debtLimit);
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
			writer.Write((byte)3);
			writer.Write(PlayerData.UnassignedTeam);
			writer.Write(2);
			writer.Write("gold");
			writer.Write((long)0);
			writer.Write("gold");
			writer.Write((long)0);
			writer.Write(0);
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
		var ore = new ResourceDef("ore") { StorageLimit = (Fixed64)5 };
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
		Assert.Equal((Fixed64)5, restored.Resources.Get(3, ore));
		Assert.True(target.TryGetPlayer(3, out var player));
		Assert.False(player.TryGetGlobalResource("ore", out _));
	}

	[Fact]
	public async Task SnapshotRestoresStorageLimitOverrides()
	{
		using var source = new GameCore();
		var world = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		var ore = new ResourceDef("ore") { StorageLimit = (Fixed64)5 };
		world.Resources.Add(3, ore, (Fixed64)12);
		source.Step();
		world.Resources.SetStorageLimit(3, ore, (Fixed64)20);
		world.Resources.Add(3, ore, (Fixed64)6);
		source.Step();
		source.Pause();

		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, TestContext.Current.CancellationToken);

		using var target = new GameCore();
		target.Pause();
		snapshot.Apply(target);
		var restored = target.GetWorld(WorldKey.Primary);

		Assert.Equal((Fixed64)20, restored.Resources.GetStorageLimit(3, ore));
		Assert.Equal((Fixed64)11, restored.Resources.Get(3, ore));
	}

	[Fact]
	public async Task SnapshotApplyRejectsPendingResourceChanges()
	{
		using var source = new GameCore();
		source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1)));
		source.Pause();
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, TestContext.Current.CancellationToken);

		using var target = new GameCore();
		target.Pause();
		var gold = new ResourceDef("gold") { IsGlobal = true };
		target.Resources.Add(1, gold, (Fixed64)1);

		Assert.Throws<InvalidOperationException>(() => snapshot.Apply(target));
		Assert.True(target.Resources.HasPendingChanges);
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
