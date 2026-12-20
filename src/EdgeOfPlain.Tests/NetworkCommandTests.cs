using System;
using System.IO;
using System.Linq;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Net;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class NetworkCommandTests
{
	private struct NumberCommand : INetworkCommand
	{
		public int Value;
		public void Serialize(CommandWriter writer) => writer.WriteInt32(Value);
		public void Deserialize(CommandReader reader) => Value = reader.ReadInt32();
	}

	private readonly struct LocalCommand : ICommand;

	private sealed class NumberApplier : ICommandApplier<NumberCommand>
	{
		public void Apply(GameWorld world, in NumberCommand command) { }
	}

	private sealed class LocalApplier : ICommandApplier<LocalCommand>
	{
		public void Apply(GameWorld world, in LocalCommand command) { }
	}

	[Fact]
	public void InvalidFrameCannotLeavePartialCommandsOrDuplicateThemOnRetry()
	{
		var content = GameContent.CreateDefault();
		content.Commands.RegisterApplier(new NumberApplier());
		content.Commands.Seal();
		var input = new NetworkCommandInput(content);
		input.Add(new NumberCommand { Value = 42 });
		var malformed = input.Flush().Concat(new byte[] { 255 }).ToArray();
		var frame = new TurnFrame(1, [new PlayerCommands(0, malformed)]);
		var bus = new CommandBus();
		for (var attempt = 0; attempt < 2; attempt++)
		{
			Assert.Throws<InvalidDataException>(() => NetworkCommands.Enqueue(frame, bus, content));
			Assert.Equal(0, bus.PendingCount);
		}
	}

	[Fact]
	public void InvalidLaterPlayerCannotEnqueueEarlierPlayerCommands()
	{
		var content = GameContent.CreateDefault();
		content.Commands.RegisterApplier(new NumberApplier());
		content.Commands.Seal();
		var input = new NetworkCommandInput(content);
		input.Add(new NumberCommand { Value = 42 });
		var frame = new TurnFrame(1, [new PlayerCommands(0, input.Flush()), new PlayerCommands(1, [])]);
		var bus = new CommandBus();
		Assert.Throws<InvalidDataException>(() => NetworkCommands.Enqueue(frame, bus, content));
		Assert.Equal(0, bus.PendingCount);
	}

	[Fact]
	public void CombinedGroupOf512UnitsFitsTheDefaultFrameLimit()
	{
		var content = GameContent.CreateDefault();
		content.Commands.RegisterApplier(new WaypointCommandApplier());
		content.Commands.Seal();
		var input = new NetworkCommandInput(content);
		input.Add(new WaypointCommand(new UnitGroup(Enumerable.Range(1, 512).Select(i => new UnitId(i)).ToArray()),
			WaypointType.Move, WaypointAddType.Replace, new GroundTarget(Vector2d.Zero)) { WorldKey = WorldKey.Primary });
		var payload = input.Flush();
		Assert.True(payload.Length < BattleRoomOptions.DefaultMaxPayloadBytes);
		var bus = new CommandBus();
		NetworkCommands.Enqueue(new TurnFrame(1, [new PlayerCommands(0, payload)]), bus, content);
		Assert.Equal(512, Assert.Single(bus.Pending<WaypointCommand>()).Units.Count);
	}

	[Fact]
	public void FlushUsesTheRoomLimitAndKeepsCommandsWhenTheLimitIsExceeded()
	{
		var content = GameContent.CreateDefault();
		content.Commands.RegisterApplier(new NumberApplier());
		content.Commands.Seal();
		var input = new NetworkCommandInput(content);
		for (var i = 0; i < 600; i++) input.Add(new NumberCommand { Value = i });

		Assert.Throws<InvalidOperationException>(() => input.Flush());
		Assert.Equal(600, input.Count);
		var payload = input.Flush(8192);
		Assert.True(payload.Length > BattleRoomOptions.DefaultMaxPayloadBytes);
		Assert.Equal(0, input.Count);
		var bus = new CommandBus();
		NetworkCommands.Enqueue(new TurnFrame(1, [new PlayerCommands(0, payload)]), bus, content);
		Assert.Equal(600, bus.Count<NumberCommand>());
		Assert.Equal(599, bus.Pending<NumberCommand>()[599].Value);
	}

	[Fact]
	public void TooManyCommandsCannotWrapTheWireCount()
	{
		var content = GameContent.CreateDefault();
		content.Commands.RegisterApplier(new NumberApplier());
		content.Commands.Seal();
		var input = new NetworkCommandInput(content);
		for (var i = 0; i <= ushort.MaxValue; i++) input.Add(new NumberCommand { Value = i });
		Assert.Throws<InvalidOperationException>(() => input.Flush(1024 * 1024));
		Assert.Equal(ushort.MaxValue + 1, input.Count);
	}

	[Fact]
	public void RegisteredNetworkCommandsRoundTripIntoBusInPlayerOrder()
	{
		var content = GameContent.CreateDefault();
		content.Commands.RegisterApplier(new LocalApplier());
		content.Commands.RegisterApplier(new NumberApplier());
		content.Commands.Seal();
		Assert.Single(content.Commands.NetworkSignatures);
		Assert.Contains(nameof(NumberCommand), content.Commands.NetworkSignatures[0]);

		var first = new NetworkCommandInput(content);
		first.Add(new NumberCommand { Value = 7 });
		first.Add(new NumberCommand { Value = 9 });
		var second = new NetworkCommandInput(content);
		second.Add(new NumberCommand { Value = 11 });
		var frame = new TurnFrame(1, [new PlayerCommands(0, first.Flush()), new PlayerCommands(1, second.Flush())]);
		var bus = new CommandBus();
		NetworkCommands.Enqueue(frame, bus, content);
		Assert.Equal([7, 9, 11], new[]
		{
			bus.Pending<NumberCommand>()[0].Value,
			bus.Pending<NumberCommand>()[1].Value, bus.Pending<NumberCommand>()[2].Value
		});
		Assert.Equal(0, first.Count);
		Assert.Throws<InvalidOperationException>(() => content.Commands.FindNetwork(typeof(LocalCommand)));
	}
}