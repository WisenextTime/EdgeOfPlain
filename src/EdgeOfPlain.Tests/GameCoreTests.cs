using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class GameCoreTests
{
	private readonly GameContent _content = TestBlueprints.CreateAndSeal();

	private readonly struct CorePingCommand(int value) : ICommand
	{
		public readonly int Value = value;
	}

	private sealed class CorePingApplier(List<int> sink) : ICoreCommandApplier<CorePingCommand>
	{
		public void Apply(GameCore core, in CorePingCommand command) => sink.Add(command.Value);
	}

	[Fact]
	public void WorldsAreKeyedAndCounted()
	{
		using var core = new GameCore(_content);
		var first = core.CreateWorld(new WorldKey(1), GameMap.Build(new Map(2, 2), _content));
		var second = core.CreateWorld(new WorldKey(2), GameMap.Build(new Map(2, 2), _content));

		Assert.Equal(2, core.Count);
		Assert.Same(first, core.GetWorld(new WorldKey(1)));
		Assert.Same(second, core.GetWorld(new WorldKey(2)));
		Assert.Equal(new WorldKey(2), core.KeyOf(second));
	}

	[Fact]
	public void DuplicateOrInvalidKeysAreRejected()
	{
		using var core = new GameCore(_content);
		var map = GameMap.Build(new Map(2, 2), _content);
		core.CreateWorld(new WorldKey(1), map);

		Assert.Throws<InvalidOperationException>(() => core.CreateWorld(new WorldKey(1), map));
		Assert.Throws<ArgumentOutOfRangeException>(() => core.CreateWorld(WorldKey.Invalid, map));
		Assert.Throws<InvalidOperationException>(() => core.GetWorld(new WorldKey(9)));
	}

	[Fact]
	public void CommandsReachTheWorldTheyName()
	{
		using var core = new GameCore(_content);
		var first = core.CreateWorld(new WorldKey(1), GameMap.Build(new Map(4, 4), _content));
		var second = core.CreateWorld(new WorldKey(2), GameMap.Build(new Map(4, 4), _content));
		first.Dispatcher.Register(new SpawnEntityApplier());
		second.Dispatcher.Register(new SpawnEntityApplier());

		var def = TestBlueprints.Unit("coreUnit");
		var transform = new TransformComponent { Position = new Vector2d((Fixed64)1, (Fixed64)1) };

		core.Enqueue(new SpawnEntityCommand(def, transform) { WorldKey = new WorldKey(2) });
		core.Step();

		Assert.Equal(0, first.World.Size);
		Assert.Equal(1, second.World.Size);
	}

	[Fact]
	public void CommandsWithoutWorldScopeAreHandledByTheCore()
	{
		using var core = new GameCore(_content);
		var world = core.CreateWorld(new WorldKey(1), GameMap.Build(new Map(4, 4), _content));
		var seen = new List<int>();
		core.Dispatcher.Register(new CorePingApplier(seen));

		core.Enqueue(new CorePingCommand(7));

		Assert.Equal(0, world.Commands.PendingCount);
		core.Step();
		Assert.Equal([7], seen);
		Assert.Empty(core.Commands.PendingTypes);
	}

	[Fact]
	public void WorldScopedCommandWithoutKeyIsRejected()
	{
		using var core = new GameCore(_content);
		core.CreateWorld(new WorldKey(1), GameMap.Build(new Map(2, 2), _content));

		var def = TestBlueprints.Unit("coreUnit");

		Assert.Throws<InvalidOperationException>(() =>
			core.Enqueue(new SpawnEntityCommand(def, new TransformComponent())));
	}

	[Fact]
	public void PausedCoreDoesNotApplyCoreCommands()
	{
		using var core = new GameCore(_content);
		var seen = new List<int>();
		core.Dispatcher.Register(new CorePingApplier(seen));
		core.Enqueue(new CorePingCommand(3));

		core.Pause();
		core.Step();

		Assert.Empty(seen);
		Assert.Equal(1, core.Commands.PendingCount);

		core.Resume();
		core.Step();

		Assert.Equal([3], seen);
	}

	[Fact]
	public void UnknownWorldIsRejected()
	{
		using var core = new GameCore(_content);
		core.CreateWorld(new WorldKey(1), GameMap.Build(new Map(2, 2), _content));

		var def = TestBlueprints.Unit("coreUnit");
		var command = new SpawnEntityCommand(def, new TransformComponent()) { WorldKey = new WorldKey(7) };

		Assert.Throws<InvalidOperationException>(() => core.Enqueue(command));
	}

	[Fact]
	public void PlayerDataIsLookedUpByPlayerId()
	{
		using var core = new GameCore(_content);
		var data = core.GetOrCreatePlayer(7);
		core.SetPlayerTeam(7, 2);

		Assert.Same(data, core.GetOrCreatePlayer(7));
		Assert.Equal(2, data.Team);
		Assert.Equal(2, core.GetPlayerTeam(7));
		Assert.True(core.TryGetPlayerTeam(7, out var team));
		Assert.Equal(2, team);
		Assert.True(core.TryGetPlayer(7, out var player));
		Assert.Same(data, player);

		core.SetPlayerTeam(7, 5);
		Assert.Equal(5, data.Team);
		Assert.Equal(5, core.GetPlayerTeam(7));

		var other = core.GetOrCreatePlayer(8);
		Assert.Equal(PlayerData.UnassignedTeam, other.Team);
		Assert.Equal(PlayerData.UnassignedTeam, core.GetPlayerTeam(8));
		Assert.False(core.TryGetPlayerTeam(8, out _));

		var neutral = core.GetOrCreatePlayer(-1);
		Assert.Same(neutral, core.GetOrCreatePlayer(-1));
		Assert.Equal(PlayerData.NeutralTeam, neutral.Team);
		Assert.True(core.TryGetPlayer(-1, out var neutralPlayer));
		Assert.Same(neutral, neutralPlayer);
		Assert.True(core.TryGetPlayerTeam(-1, out var neutralPlayerTeam));
		Assert.Equal(PlayerData.NeutralTeam, neutralPlayerTeam);

		core.SetPlayerTeam(1, PlayerData.NeutralTeam);
		Assert.Equal(PlayerData.NeutralTeam, core.GetPlayerTeam(1));
		Assert.True(core.TryGetPlayerTeam(1, out var neutralTeam));
		Assert.Equal(PlayerData.NeutralTeam, neutralTeam);

		core.SetPlayerTeam(1, PlayerData.UnassignedTeam);
		Assert.Equal(PlayerData.UnassignedTeam, core.GetPlayerTeam(1));
		Assert.False(core.TryGetPlayerTeam(1, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => core.SetPlayerTeam(1, PlayerData.UnassignedTeam - 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => core.SetPlayerTeam(-2, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => core.GetOrCreatePlayer(-2));
	}

	[Fact]
	public void UnitOwnershipResolvesTeamThroughTheCoreTable()
	{
		using var core = new GameCore(_content);
		var game = core.CreateWorld(new WorldKey(1), GameMap.Build(new Map(4, 4), _content));
		game.Dispatcher.Register(new SpawnEntityApplier());

		var def = TestBlueprints.Unit("ownedUnit");
		core.Enqueue(new SpawnEntityCommand(def, new TransformComponent())
		{
			PlayerId = 7,
			WorldKey = new WorldKey(1),
		});
		core.Step();

		var entity = default(Entity);
		game.World.Query(new QueryDescription().WithAll<OwnerComponent>(),
			(Entity candidate, ref OwnerComponent _) => entity = candidate);
		var owner = entity.Get<OwnerComponent>();
		Assert.Equal(7, owner.PlayerId);

		core.SetPlayerTeam(7, 1);
		Assert.Equal(1, core.GetOrCreatePlayer(owner.PlayerId).Team);
		Assert.Equal(1, core.GetPlayerTeam(owner.PlayerId));
		core.SetPlayerTeam(7, 0);
		Assert.Equal(0, core.GetOrCreatePlayer(owner.PlayerId).Team);
		Assert.Equal(0, core.GetPlayerTeam(owner.PlayerId));
	}

	[Fact]
	public void RegistryAssignsIdentifiersInRegistrationOrder()
	{
		using var world = World.Create();
		var registry = new UnitRegistry();
		var first = world.Create(new TransformComponent());
		var second = world.Create(new TransformComponent());

		var a = registry.Register(first);
		var b = registry.Register(second);

		Assert.Equal(new UnitId(1), a);
		Assert.Equal(new UnitId(2), b);
		Assert.Equal(a, registry.Register(first));
		Assert.Equal(2, registry.Count);
		Assert.True(registry.TryGet(a, out var resolved));
		Assert.Equal(first, resolved);
	}

	[Fact]
	public void RegistryDropsStaleEntriesOnResolve()
	{
		using var world = World.Create();
		var registry = new UnitRegistry();
		var entity = world.Create(new TransformComponent());
		var id = registry.Register(entity);
		world.Destroy(entity);

		Assert.False(registry.TryResolve(world, id, out _));
		Assert.Equal(0, registry.Count);
	}

	[Fact]
	public void RegistryUnregistersExplicitly()
	{
		using var world = World.Create();
		var registry = new UnitRegistry();
		var entity = world.Create(new TransformComponent());
		var id = registry.Register(entity);

		registry.Unregister(entity);

		Assert.False(registry.TryGet(id, out _));
		Assert.False(registry.TryGet(entity, out _));
	}
}
