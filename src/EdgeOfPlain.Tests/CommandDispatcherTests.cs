using System.Collections.Generic;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class CommandDispatcherTests
{
	private readonly struct DamageCommand(int value) : ICommand
	{
		public readonly int Value = value;
	}

	private readonly struct HealedCommand(int value) : ICommand
	{
		public readonly int Value = value;
	}

	private sealed class Recorder<TCommand>(List<TCommand> sink) : ICommandApplier<TCommand>
		where TCommand : struct, ICommand
	{
		public void Apply(GameWorld world, in TCommand command) => sink.Add(command);
	}

	private sealed class HealingApplier(CommandBus bus) : ICommandApplier<DamageCommand>
	{
		public void Apply(GameWorld world, in DamageCommand command) => bus.Enqueue(new HealedCommand(command.Value));
	}

	private sealed class RecursiveDamageApplier(CommandBus bus, List<DamageCommand> seen) : ICommandApplier<DamageCommand>
	{
		public void Apply(GameWorld world, in DamageCommand command)
		{
			seen.Add(command);
			if (command.Value < 2) bus.Enqueue(new DamageCommand(command.Value + 1));
		}
	}

	[Fact]
	public void ApplyAllDispatchesInEnqueueOrderAndClearsTheBus()
	{
		var content = GameContent.CreateDefault();
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), content), content);
		var bus = world.Commands;
		var dispatcher = world.Dispatcher;
		var seen = new List<DamageCommand>();
		dispatcher.Register(new Recorder<DamageCommand>(seen));

		bus.Enqueue(new DamageCommand(1));
		bus.Enqueue(new DamageCommand(2));
		bus.Enqueue(new DamageCommand(3));

		Assert.Equal(3, dispatcher.ApplyAll(world));
		Assert.Equal([1, 2, 3], seen.ConvertAll(command => command.Value));
		Assert.Empty(bus.PendingTypes);
		Assert.Equal(0, bus.Count<DamageCommand>());
	}

	[Fact]
	public void CommandsEnqueuedByAnApplierAreAppliedInTheSameCall()
	{
		var content = GameContent.CreateDefault();
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), content), content);
		var bus = world.Commands;
		var dispatcher = world.Dispatcher;
		var healed = new List<HealedCommand>();
		dispatcher.Register(new HealingApplier(bus));
		dispatcher.Register(new Recorder<HealedCommand>(healed));

		bus.Enqueue(new DamageCommand(7));

		Assert.Equal(2, dispatcher.ApplyAll(world));
		Assert.Equal(7, healed[0].Value);
		Assert.Empty(bus.PendingTypes);
	}

	[Fact]
	public void SameTypeCommandsEnqueuedByAnApplierAreAppliedOnTheNextPass()
	{
		var content = GameContent.CreateDefault();
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), content), content);
		var bus = world.Commands;
		var dispatcher = world.Dispatcher;
		var seen = new List<DamageCommand>();
		dispatcher.Register(new RecursiveDamageApplier(bus, seen));

		bus.Enqueue(new DamageCommand(1));

		Assert.Equal(2, dispatcher.ApplyAll(world));
		Assert.Equal(2, seen.Count);
		Assert.Empty(bus.PendingTypes);
	}

	[Fact]
	public void UnhandledCommandTypesAreDropped()
	{
		var content = GameContent.CreateDefault();
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), content), content);
		var bus = world.Commands;
		var dispatcher = world.Dispatcher;

		bus.Enqueue(new DamageCommand(1));

		Assert.Equal(0, dispatcher.ApplyAll(world));
		Assert.Empty(bus.PendingTypes);
	}

	[Fact]
	public void ResetClearsWhateverIsStillPending()
	{
		var bus = new CommandBus();
		var dispatcher = new CommandDispatcher(bus);

		bus.Enqueue(new DamageCommand(1));
		dispatcher.Clear();

		Assert.Empty(bus.PendingTypes);
	}

	[Fact]
	public void EntityDiedApplierDestroysTheEntity()
	{
		var content = GameContent.CreateDefault();
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), content), content);
		var doomed = world.World.Create(new HealthComponent { Health = 0 });
		var survivor = world.World.Create(new HealthComponent { Health = 4 });
		world.Units.Register(doomed);
		world.Units.Register(survivor);

		world.Dispatcher.Register(new DeleteEntityApplier());

		new EntityDeathQueueSystem().Operation(world.QueueView());

		Assert.Equal(1, world.ApplyCommands());
		Assert.False(doomed.IsAlive());
		Assert.True(survivor.IsAlive());
	}
}
