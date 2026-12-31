using System;
using System.Diagnostics;
using System.Threading;
using Arch.Core;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Net;
using EdgeOfPlain.Net.Client;
using EdgeOfPlain.Net.Server;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

internal struct SyncValue { public int Value; }

internal struct IncrementCommand : INetworkCommand, IWorldScopedCommand
{
	public int Amount;
	public WorldKey WorldKey { get; set; }

	public void Serialize(CommandWriter writer)
	{
		writer.WriteInt32(Amount);
		writer.WriteWorldKey(WorldKey);
	}

	public void Deserialize(CommandReader reader)
	{
		Amount = reader.ReadInt32();
		WorldKey = reader.ReadWorldKey();
	}
}

internal sealed class IncrementApplier : ICommandApplier<IncrementCommand>
{
	public void Apply(GameWorld world, in IncrementCommand command)
	{
		var amount = command.Amount;
		world.World.Query(new QueryDescription().WithAll<SyncValue>(), (ref SyncValue value) => value.Value += amount);
	}
}

internal sealed class NetworkTestSession : IDisposable
{
	public const string Checksum = "network-tests";
	public GameContent Content { get; } = GameContent.CreateDefault();
	public ServerNetNode Server { get; }
	public ClientNetNode First { get; }
	public ClientNetNode Second { get; }
	public GameCore FirstCore { get; }
	public GameCore SecondCore { get; }
	public static Fixed64 Delta => (Fixed64)0.1;
	public INetNode[] Nodes => [Server, First, Second];

	public NetworkTestSession(NetworkOptions? options = null, int administrator = 0)
	{
		FirstCore = new GameCore(Content);
		SecondCore = new GameCore(Content);
		Content.Commands.RegisterApplier(new IncrementApplier());
		Content.Commands.Seal();
		Server = new ServerNetNode(Content, 0, 2, Checksum, options);
		First = new ClientNetNode(Content, "127.0.0.1", Server.LocalPort, Checksum, "Alice", options);
		PumpUntil(() => First.PlayerId is not null, Server, First);
		Second = new ClientNetNode(Content, "127.0.0.1", Server.LocalPort, Checksum, "Bob", options);
		PumpUntil(() => Second.PlayerId is not null, Nodes);
		Server.SetAdministrator(administrator);
		Server.StartMatch(new Map(2, 2));
		PumpUntil(() => First.PendingMap is not null && First.PendingWorldSeed is not null &&
		                Second.PendingMap is not null && Second.PendingWorldSeed is not null, Nodes);
		var firstWorld = FirstCore.CreateWorld(WorldKey.Primary, GameMap.Build(First.PendingMap!.Value, Content),
			First.PendingWorldSeed!.Value);
		var secondWorld = SecondCore.CreateWorld(WorldKey.Primary, GameMap.Build(Second.PendingMap!.Value, Content),
			Second.PendingWorldSeed!.Value);
		First.BindGameCore(FirstCore, Delta);
		Second.BindGameCore(SecondCore, Delta);
		First.MarkWorldReady(firstWorld);
		Second.MarkWorldReady(secondWorld);
		PumpUntil(() => First.IsStarted && Second.IsStarted, Nodes);
	}

	public NetworkCommandInput Input(int amount)
	{
		var input = new NetworkCommandInput(Content);
		input.Add(new IncrementCommand { Amount = amount, WorldKey = new WorldKey(1) });
		return input;
	}

	public static UnitId AddValue(GameCore core, int value)
	{
		var world = core.GetWorld(WorldKey.Primary);
		return world.Units.Register(world.World.Create(new SyncValue { Value = value }));
	}

	public static int ReadValue(GameCore core, UnitId id)
	{
		var world = core.GetWorld(WorldKey.Primary);
		Assert.True(world.TryResolve(id, out var handle));
		return world.World.Get<SyncValue>(handle.Value).Value;
	}

	public void Step(long tick)
	{
		PumpUntil(() => First.AvailableFrames > 0 && Second.AvailableFrames > 0, Nodes);
		Assert.True(First.TryStepWorld(tick, FirstCore, Delta));
		Assert.True(Second.TryStepWorld(tick, SecondCore, Delta));
	}

	public static void PumpUntil(Func<bool> done, params INetNode[] nodes)
		=> PumpUntil(done, static fn => fn(), nodes);

	public static void PumpUntil<TState>(TState state, Func<TState, bool> done, params INetNode[] nodes)
	{
		var watch = Stopwatch.StartNew();
		while (watch.Elapsed < TimeSpan.FromSeconds(10))
		{
			foreach (var node in nodes) node.PollEvents();
			if (done(state)) return;
			Thread.Sleep(1);
		}
		Assert.Fail("Timed out waiting for the network state.");
	}

	public static void PumpFor(TimeSpan duration, params INetNode[] nodes)
	{
		var watch = Stopwatch.StartNew();
		while (watch.Elapsed < duration)
		{
			foreach (var node in nodes) node.PollEvents();
			Thread.Sleep(1);
		}
	}

	public void Dispose()
	{
		First.Dispose();
		Second.Dispose();
		Server.Dispose();
		FirstCore.Dispose();
		SecondCore.Dispose();
	}
}

internal sealed class ManualNetworkTime : TimeProvider
{
	private long _timestamp;
	public override long TimestampFrequency => TimeSpan.TicksPerSecond;
	public override long GetTimestamp() => _timestamp;
	public void Advance(TimeSpan elapsed) => _timestamp += elapsed.Ticks;
}