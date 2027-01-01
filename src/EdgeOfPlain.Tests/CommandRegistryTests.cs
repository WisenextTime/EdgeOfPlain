using System;
using System.Collections.Generic;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class CommandRegistryTests
{
	private readonly struct PingCommand(int value) : ICommand
	{
		public readonly int Value = value;
	}

	private sealed class PingApplier(List<int> sink) : ICommandApplier<PingCommand>
	{
		public void Apply(GameWorld world, in PingCommand command) => sink.Add(command.Value);
	}

	private sealed class CountingQueue : IQueueSystem
	{
		public int Calls;

		public void Operation(QueueWorld world) => Calls++;
	}

	private sealed class TestMod : Mod
	{
		public override ModInfo ModInfo { get; } = new("testcmd", new Version(1, 0, 0));
	}

	private readonly GameContent _content = TestBlueprints.CreateAndSeal();

	[Fact]
	public void ModContextRegistersAnApplierThatDispatchesCommands()
	{
		var seen = new List<int>();
		using var context = new ModContext(new TestMod(), _content);
		context.AddApplier(new PingApplier(seen));

		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);
		var bus = world.Commands;
		var dispatcher = world.Dispatcher;

		bus.Enqueue(new PingCommand(7));

		Assert.Equal(1, dispatcher.ApplyAll(world));
		Assert.Equal([7], seen);
		Assert.Empty(bus.PendingTypes);
	}

	[Fact]
	public void RegisteringASecondApplierForTheSameCommandThrows()
	{
		using var first = new ModContext(new TestMod(), _content);
		first.AddApplier(new PingApplier([]));

		using var second = new ModContext(new TestMod(), _content);

		var exception = Assert.Throws<InvalidOperationException>(() => second.AddApplier(new PingApplier([])));
		Assert.Contains("already registered", exception.Message);
	}

	[Fact]
	public void SealedRegistryRejectsFurtherRegistration()
	{
		_content.Commands.Seal();
		_content.Systems.Seal();

		using var context = new ModContext(new TestMod(), _content);

		Assert.True(_content.Commands.IsSealed);
		Assert.True(_content.Systems.IsSealed);
		Assert.Throws<InvalidOperationException>(() => context.AddApplier(new PingApplier([])));
		Assert.Throws<InvalidOperationException>(() => context.AddQueue(new CountingQueue()));
	}

	[Fact]
	public void FailedModContextReturnsItsRegistrations()
	{
		var context = new ModContext(new TestMod(), _content);
		context.AddApplier(new PingApplier([]));
		context.AddQueue(new CountingQueue());

		Assert.Equal(1, _content.Commands.ApplierCount);
		Assert.Equal(1, _content.Systems.QueueCount);

		context.Return();

		Assert.Equal(0, _content.Commands.ApplierCount);
		Assert.Equal(0, _content.Systems.QueueCount);
		Assert.Null(_content.Commands.FindApplier(typeof(PingCommand)));
	}

	[Fact]
	public void GameWorldRunsQueuesRegisteredByMods()
	{
		var queue = new CountingQueue();
		using var context = new ModContext(new TestMod(), _content);
		context.AddQueue(queue);

		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);

		world.RunQueues();
		world.Step();
		world.Step();

		Assert.Equal(3, queue.Calls);

		world.IsPaused = true;
		Assert.Equal(0, world.RunQueues());
		Assert.Equal(0, world.Step());
		Assert.Equal(3, queue.Calls);
	}

	[Fact]
	public void GameWorldStepExecutesEntityDeathQueueAndAppliesDelete()
	{
		using var context = new ModContext(new TestMod(), _content);
		context.AddQueue(new EntityDeathQueueSystem());
		context.AddApplier(new DeleteEntityApplier());

		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);
		var doomed = world.World.Create(new HealthComponent { MaxHealth = 10, Health = 0 });
		var survivor = world.World.Create(new HealthComponent { MaxHealth = 10, Health = 5 });
		var doomedId = world.Units.Register(doomed);
		var survivorId = world.Units.Register(survivor);

		var applied = world.Step();

		Assert.Equal(1, applied);
		Assert.False(doomed.IsAlive());
		Assert.False(world.Units.TryResolve(world.World, doomedId, out _));
		Assert.True(survivor.IsAlive());
		Assert.True(world.Units.TryResolve(world.World, survivorId, out _));
	}

	[Fact]
	public void BaseModRegistersItsQueuesAndAppliers()
	{
		using var io = new GameIoScope();
		io.Assets.AddText("/base/Textures/Icons/emoji.atlas", TestIcons.AtlasText);
		TestIcons.RegisterResourceOperator(io.Reader);

		var content = GameContent.CreateDefault();
		var mod = new BaseMod();
		using var context = new ModContext(mod, content, io.Reader);
		mod.InitMod(context);

		Assert.Equal(5, content.Commands.ApplierCount);
		Assert.NotNull(content.Commands.FindApplier(typeof(SpawnEntityCommand)));
		Assert.NotNull(content.Commands.FindApplier(typeof(DeleteEntityCommand)));
		Assert.NotNull(content.Commands.FindApplier(typeof(SetFogOfWarCommand)));
		Assert.NotNull(content.Commands.FindApplier(typeof(SetLocomotionModeCommand)));
		Assert.Equal(1, content.Systems.QueueCount);
		Assert.Equal(12, content.Systems.FrameSystemCount);

		content.Icons.Seal();
		context.Return();
	}
}
