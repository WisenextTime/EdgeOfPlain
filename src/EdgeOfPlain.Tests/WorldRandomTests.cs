using System.IO;
using System.Threading.Tasks;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class WorldRandomTests
{
	[Fact]
	public void WorldRandomIsRegisteredServiceAndAdvancesInPlace()
	{
		var content = GameContent.CreateDefault();
		var seed = new WorldRandomSeed(42ul, 99ul);
		using var worldA = new GameWorld(GameMap.Build(new Map(2, 2), content), content, seed);
		using var worldB = new GameWorld(GameMap.Build(new Map(2, 2), content), content, seed);

		Assert.Same(worldA.Random, worldA.GetService<WorldRandom>());
		Assert.Equal(seed, worldA.Random.Initial);

		var first = worldA.Random.NextUint();
		var second = worldA.Random.NextUint();
		Assert.NotEqual(first, second);
		Assert.Equal(first, worldB.Random.NextUint());
		Assert.Equal(second, worldB.Random.NextUint());
	}

	[Fact]
	public void StateHashChangesWhenWorldRandomAdvances()
	{
		var content = GameContent.CreateDefault();
		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(2, 2), content), 123ul, 456ul);

		var before = GameSnapshot.ComputeStateHash(core);
		_ = world.Random.NextUint();
		var after = GameSnapshot.ComputeStateHash(core);

		Assert.NotEqual(before, after);
	}

	[Fact]
	public async Task SnapshotPreservesWorldRandomStateAndInitialSeedAcrossAdopt()
	{
		var content = GameContent.CreateDefault();
		var seed = new WorldRandomSeed(0xDEADBEEF12345678ul, 0xCAFEBABE87654321ul);
		using var source = new GameCore(content);
		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(2, 2), content), seed);
		for (var i = 0; i < 7; i++) _ = sourceWorld.Random.NextUint();
		var expectedState = sourceWorld.Random.GetState();

		source.Pause();
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, content, TestContext.Current.CancellationToken);

		using var target = new GameCore(content);
		var retained = target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), content), 999ul, 1ul);
		target.Pause();
		snapshot.Apply(target);

		Assert.Same(retained, target.GetWorld(WorldKey.Primary));
		Assert.Same(retained.Random, retained.GetService<WorldRandom>());
		Assert.Equal(seed, retained.Random.Initial);
		Assert.Equal(expectedState, retained.Random.GetState());
		Assert.Equal(GameSnapshot.ComputeStateHash(source), GameSnapshot.ComputeStateHash(target));

		for (var i = 0; i < 16; i++)
			Assert.Equal(sourceWorld.Random.NextUint(), retained.Random.NextUint());
	}

	[Fact]
	public void ReadSnapshotRejectsEvenIncrement()
	{
		var content = GameContent.CreateDefault();
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), content), content);
		using var stream = new MemoryStream();
		using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
		{
			writer.Write(123ul);
			writer.Write(4ul); // invalid: PCG increment must be odd
			writer.Write(1ul);
			writer.Write(2ul);
		}
		stream.Position = 0;
		using var reader = new BinaryReader(stream);
		var snapshotReader = new WorldSnapshotReader(reader, []);

		Assert.Throws<InvalidDataException>(() => world.Random.ReadSnapshot(snapshotReader, world));
	}

	[Fact]
	public void NetworkMatchInitializesIdenticalWorldRandomStateOnAllClients()
	{
		using var room = new NetworkTestSession();
		var firstWorld = room.FirstCore.GetWorld(WorldKey.Primary);
		var secondWorld = room.SecondCore.GetWorld(WorldKey.Primary);

		Assert.Equal(firstWorld.Random.Initial, secondWorld.Random.Initial);
		Assert.Equal(GameSnapshot.ComputeStateHash(room.FirstCore), GameSnapshot.ComputeStateHash(room.SecondCore));

		for (var i = 0; i < 10; i++)
			Assert.Equal(firstWorld.Random.NextUint(), secondWorld.Random.NextUint());
	}
}
