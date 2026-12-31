using System;
using System.Threading;
using System.Threading.Tasks;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Net;
using Xunit;

using static EdgeOfPlain.Tests.NetworkTestSession;
// ReSharper disable AccessToDisposedClosure

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class SynchronizationTests
{
	// ReSharper disable once NotAccessedField.Local
	private struct LocalEntityLink { public Arch.Core.Entity Target; }

	[Fact]
	public async Task ClientTimesOutWhenTheServerStopsCoordinatingSynchronization()
	{
		var time = new ManualNetworkTime();
		using var room = new NetworkTestSession(new NetworkOptions
		{
			TimeProvider = time, SynchronizationTimeout = TimeSpan.FromSeconds(2),
		});
		var sync = room.Server.SynchronizeAsync(TestContext.Current.CancellationToken);
		PumpUntil(() => room.First.IsSynchronizing, room.Server, room.First);
		time.Advance(TimeSpan.FromSeconds(3));
		room.First.PollEvents();
		Assert.Equal(ClientConnectionStatus.Disconnected, room.First.Status);
		Assert.Equal(ConnectionRejection.SynchronizationTimeout, room.First.Rejection);
		Assert.True(room.FirstCore.IsPaused);
		PumpUntil(() => sync.IsCompleted, room.Server, room.Second);
		await Assert.ThrowsAnyAsync<Exception>(() => sync);
	}

	[Fact]
	public async Task UnsupportedComponentFailsSynchronizationWithoutResumingClients()
	{
		using var room = new NetworkTestSession();
		var world = room.FirstCore.GetWorld(WorldKey.Primary);
		var target = world.World.Create(new SyncValue());
		world.World.Create(new LocalEntityLink { Target = target });
		var sync = room.Server.SynchronizeAsync(TestContext.Current.CancellationToken);
		PumpUntil(() => sync.IsCompleted && room.First.Status == ClientConnectionStatus.Disconnected &&
		                room.Second.Status == ClientConnectionStatus.Disconnected, room.Nodes);
		await Assert.ThrowsAsync<InvalidOperationException>(() => sync);
		Assert.IsType<NotSupportedException>(room.First.SynchronizationError);
		Assert.True(room.FirstCore.IsPaused);
		Assert.True(room.SecondCore.IsPaused);
	}

	[Fact]
	public async Task AdministratorStateReplacesAllWorldsAndEveryClientWaitsForResume()
	{
		using var room = new NetworkTestSession(administrator: 1);
		var firstId = AddValue(room.FirstCore, 3);
		var authorityId = AddValue(room.SecondCore, 47);
		room.FirstCore.CreateWorld(new WorldKey(3), GameMap.Build(new Map(1, 1), room.Content));
		room.SecondCore.CreateWorld(new WorldKey(2), GameMap.Build(new Map(3, 2), room.Content));
		var previousPrimary = room.FirstCore.GetWorld(WorldKey.Primary);
		var sync = room.Server.SynchronizeAsync(TestContext.Current.CancellationToken);
		PumpUntil(() => room.First.IsSynchronizing, room.Server, room.First);
		Assert.False(sync.IsCompleted);
		Assert.True(room.FirstCore.IsPaused);
		Assert.False(room.First.TryStepWorld(1, room.FirstCore, Delta));
		Assert.Throws<InvalidOperationException>(() => room.First.Submit(1, new NetworkCommandInput(room.Content)));
		PumpUntil(() => sync.IsCompleted && room.First.IsStarted && room.Second.IsStarted, room.Nodes);
		await sync;
		Assert.Same(previousPrimary, room.FirstCore.GetWorld(WorldKey.Primary));
		Assert.Equal(47, ReadValue(room.FirstCore, authorityId));
		Assert.Equal(47, ReadValue(room.SecondCore, authorityId));
		Assert.Equal(firstId, authorityId);
		Assert.False(room.FirstCore.TryGetWorld(new WorldKey(3), out _));
		Assert.Equal(3, room.FirstCore.GetWorld(new WorldKey(2)).Map.Width);
		Assert.False(room.FirstCore.IsPaused);
		Assert.False(room.SecondCore.IsPaused);
	}

	[Fact]
	public async Task PauseDrainsBroadcastFramesBeforeTakingTheSnapshot()
	{
		using var room = new NetworkTestSession();
		var id = AddValue(room.FirstCore, 0);
		AddValue(room.SecondCore, 0);
		room.First.Submit(1, room.Input(3));
		room.Second.Submit(1, room.Input(4));
		PumpUntil(() => room.Server.NextTick == 2, room.Server);
		var sync = room.Server.SynchronizeAsync(TestContext.Current.CancellationToken);
		PumpUntil(() => sync.IsCompleted && room.First.IsStarted && room.Second.IsStarted, room.Nodes);
		await sync;
		Assert.Equal(1, room.First.AppliedTick);
		Assert.Equal(1, room.Second.AppliedTick);
		Assert.Equal(7, ReadValue(room.FirstCore, id));
		Assert.Equal(7, ReadValue(room.SecondCore, id));
		room.First.Submit(2, room.Input(1));
		room.Second.Submit(2, room.Input(2));
		room.Step(2);
		Assert.Equal(10, ReadValue(room.FirstCore, id));
		Assert.Equal(10, ReadValue(room.SecondCore, id));
	}

	[Fact]
	public async Task InFlightSubmissionSurvivesPauseAndIsAppliedExactlyOnce()
	{
		var time = new ManualNetworkTime();
		using var room = new NetworkTestSession(new NetworkOptions { TimeProvider = time });
		var id = AddValue(room.FirstCore, 0);
		AddValue(room.SecondCore, 90);
		room.First.Submit(1, room.Input(5));
		var sync = room.Server.SynchronizeAsync(TestContext.Current.CancellationToken);
		PumpUntil(() => sync.IsCompleted && room.First.IsStarted && room.Second.IsStarted, room.Nodes);
		await sync;
		Assert.True(room.First.HasPendingSubmission);
		Assert.False(room.Second.HasPendingSubmission);
		room.Second.Submit(1, room.Input(2));
		PumpFor(TimeSpan.FromMilliseconds(50), room.Nodes);
		time.Advance(TimeSpan.FromMilliseconds(250));
		room.Step(1);
		Assert.Equal(7, ReadValue(room.FirstCore, id));
		Assert.Equal(7, ReadValue(room.SecondCore, id));
		var secondSync = room.Server.SynchronizeAsync(TestContext.Current.CancellationToken);
		PumpUntil(() => secondSync.IsCompleted && room.First.IsStarted && room.Second.IsStarted, room.Nodes);
		await secondSync;
		Assert.Equal(7, ReadValue(room.FirstCore, id));
	}

	[Fact]
	public async Task MissingPauseAcknowledgementTimesOutAndFaultsTheTask()
	{
		var time = new ManualNetworkTime();
		using var room = new NetworkTestSession(new NetworkOptions
		{
			TimeProvider = time, SynchronizationTimeout = TimeSpan.FromSeconds(2),
		});
		var sync = room.Server.SynchronizeAsync(TestContext.Current.CancellationToken);
		PumpUntil(() => room.First.IsSynchronizing, room.Server, room.First);
		time.Advance(TimeSpan.FromSeconds(3));
		PumpUntil(() => sync.IsCompleted && room.First.Status == ClientConnectionStatus.Disconnected &&
		                room.Second.Status == ClientConnectionStatus.Disconnected, room.Nodes);
		await Assert.ThrowsAsync<TimeoutException>(() => sync);
		Assert.Equal(ConnectionRejection.SynchronizationTimeout, room.First.Rejection);
		Assert.True(room.FirstCore.IsPaused);
		Assert.True(room.SecondCore.IsPaused);
	}

	[Fact]
	public async Task CancellationClosesTheRoomAndCancelsTheTask()
	{
		using var room = new NetworkTestSession();
		using var cancellation = new CancellationTokenSource();
		var sync = room.Server.SynchronizeAsync(cancellation.Token);
		await cancellation.CancelAsync();
		PumpUntil(() => sync.IsCompleted && room.First.Status == ClientConnectionStatus.Disconnected, room.Nodes);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sync);
		Assert.Equal(0, room.Server.PlayerCount);
	}

	[Fact]
	public async Task AdministratorDisconnectCompletesTheTaskWithFailure()
	{
		using var room = new NetworkTestSession();
		var sync = room.Server.SynchronizeAsync(TestContext.Current.CancellationToken);
		PumpUntil(() => room.First.IsSynchronizing, room.Server, room.First);
		room.First.Dispose();
		PumpUntil(() => sync.IsCompleted && room.Second.Status == ClientConnectionStatus.Disconnected,
			room.Server, room.Second);
		await Assert.ThrowsAsync<InvalidOperationException>(() => sync);
		Assert.True(room.SecondCore.IsPaused);
	}

	[Theory]
	[InlineData(BattleRoomOptions.DefaultMaxSnapshotBytes + 1)]
	[InlineData(int.MaxValue)]
	public async Task ServerRejectsOversizedSnapshotBeginBeforeAllocating(int declaredLength)
	{
		var content = Core.Game.GameContent.CreateDefault();
		const string checksum = "0123456789abcdef";
		using var server = new Net.Server.ServerNetNode(
			content, 0, new BattleRoomOptions { MaxPlayers = 2, MaxSnapshotBytes = 64 }, checksum);
		var syncId = 0L;
		var requested = false;
		var rejection = ConnectionRejection.None;
		var joined = false;
		var started = false;
		LiteNetLib.NetPeer? peer = null;
		var listener = new LiteNetLib.EventBasedNetListener();
		listener.PeerConnectedEvent += connected =>
		{
			peer = connected;
			connected.Send(TurnProtocol.Join(checksum, "Admin"), TurnProtocol.Channel, TurnProtocol.Delivery);
		};
		listener.PeerDisconnectedEvent += (_, info) =>
		{
			if (info.AdditionalData is { AvailableBytes: > 0 } data)
			{
				data.GetByte();
				rejection = TurnProtocol.ReadRejection(data);
			}
		};
		listener.NetworkReceiveEvent += (_, reader, _, _) =>
		{
			try
			{
				var message = (TurnMessage)reader.GetByte();
				switch (message)
				{
					case TurnMessage.Welcome:
						joined = true;
						break;
					case TurnMessage.MapInfo:
						peer!.Send(TurnProtocol.Create(TurnMessage.Ready), TurnProtocol.Channel, TurnProtocol.Delivery);
						break;
					case TurnMessage.Start:
						started = true;
						break;
					case TurnMessage.Pause:
						syncId = reader.GetLong();
						var paused = new LiteNetLib.Utils.NetDataWriter();
						paused.Put((byte)TurnMessage.Paused);
						paused.Put(syncId);
						peer!.Send(paused, TurnProtocol.Channel, TurnProtocol.Delivery);
						break;
					case TurnMessage.RequestSnapshot:
						requested = true;
						break;
				}
			}
			finally { reader.Recycle(); }
		};
		var rawClient = new LiteNetLib.NetManager(listener);
		rawClient.Start();
		try
		{
			rawClient.Connect("127.0.0.1", server.LocalPort, TurnProtocol.ConnectionKey);
			PumpUntil(() => joined, server, new ManagerNode(rawClient));
			server.StartMatch(new Map(1, 1));
			PumpUntil(() => started, server, new ManagerNode(rawClient));

			var sync = server.SynchronizeAsync(TestContext.Current.CancellationToken);
			PumpUntil(() => requested, server, new ManagerNode(rawClient));

			var maliciousBegin = new LiteNetLib.Utils.NetDataWriter();
			maliciousBegin.Put((byte)TurnMessage.SnapshotBegin);
			maliciousBegin.Put(syncId);
			maliciousBegin.Put(declaredLength);
			maliciousBegin.Put(new byte[32]);
			peer!.Send(maliciousBegin, TurnProtocol.Channel, TurnProtocol.Delivery);

			PumpUntil(() => sync.IsCompleted && rejection != ConnectionRejection.None, server, new ManagerNode(rawClient));
			await Assert.ThrowsAnyAsync<Exception>(() => sync);
			Assert.Equal(ConnectionRejection.SynchronizationFailed, rejection);
		}
		finally
		{
			rawClient.Stop();
		}
	}

	[Theory]
	[InlineData(65)]
	[InlineData(int.MaxValue)]
	public void ClientRejectsOversizedSnapshotBeginBeforeAllocating(int declaredLength)
	{
		var content = Core.Game.GameContent.CreateDefault();
		const string checksum = "0123456789abcdef";
		var options = new BattleRoomOptions { MaxPlayers = 2, MaxSnapshotBytes = 64 };
		_ = new BattleRoom(checksum, options);
		var receivedJoin = false;
		var sentStart = false;
		var sentBadBegin = false;
		LiteNetLib.NetPeer? clientPeer = null;
		var mapBytes = System.Text.Encoding.UTF8.GetBytes(
			Tomlyn.TomlSerializer.Serialize(new Map(1, 1), content.Schema.Options));
		var listener = new LiteNetLib.EventBasedNetListener();
		listener.ConnectionRequestEvent += request => request.AcceptIfKey(TurnProtocol.ConnectionKey);
		listener.PeerConnectedEvent += peer => clientPeer = peer;
		listener.NetworkReceiveEvent += (_, reader, _, _) =>
		{
			try
			{
				var message = (TurnMessage)reader.GetByte();
				switch (message)
				{
					case TurnMessage.Join:
						receivedJoin = true;
						clientPeer!.Send(TurnProtocol.Welcome(0, options), TurnProtocol.Channel, TurnProtocol.Delivery);
						clientPeer.Send(
							TurnProtocol.Roster([new RoomPlayer(0, "Alice", 0, RoomPlayerKind.Human)], administratorId: 0),
							TurnProtocol.Channel, TurnProtocol.Delivery);
						clientPeer.Send(
							TurnProtocol.MapInfo(WorldKey.Primary, "test", "0123456789abcdef"),
							TurnProtocol.Channel, TurnProtocol.Delivery);
						break;
					case TurnMessage.MapDataRequest:
						clientPeer!.Send(
							TurnProtocol.MapData(WorldKey.Primary, mapBytes, options),
							TurnProtocol.Channel, TurnProtocol.Delivery);
						break;
					case TurnMessage.WorldSeedRequest:
						clientPeer!.Send(
							TurnProtocol.WorldSeed(TurnProtocol.ReadWorldSeedRequest(reader), WorldRandomSeed.Default),
							TurnProtocol.Channel, TurnProtocol.Delivery);
						break;
					case TurnMessage.Ready:
						if (!sentStart)
						{
							sentStart = true;
							clientPeer!.Send(TurnProtocol.Start(1), TurnProtocol.Channel, TurnProtocol.Delivery);
							var pause = new LiteNetLib.Utils.NetDataWriter();
							pause.Put((byte)TurnMessage.Pause);
							pause.Put(1L);
							pause.Put(0L);
							pause.Put(0);
							clientPeer.Send(pause, TurnProtocol.Channel, TurnProtocol.Delivery);
						}
						break;
					case TurnMessage.Paused:
						if (!sentBadBegin)
						{
							sentBadBegin = true;
							var begin = new LiteNetLib.Utils.NetDataWriter();
							begin.Put((byte)TurnMessage.SnapshotBegin);
							begin.Put(1L);
							begin.Put(declaredLength);
							begin.Put(new byte[32]);
							clientPeer!.Send(begin, TurnProtocol.Channel, TurnProtocol.Delivery);
						}
						break;
				}
			}
			finally { reader.Recycle(); }
		};
		var fakeServer = new LiteNetLib.NetManager(listener);
		fakeServer.Start(0);
		try
		{
			using var client = new Net.Client.ClientNetNode(content, "127.0.0.1", fakeServer.LocalPort, checksum, "Alice");
			using var core = new GameCore(content);
			PumpUntil(() => receivedJoin && client.PendingMap is not null && client.PendingWorldSeed is not null,
				new ManagerNode(fakeServer), client);
			var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(client.PendingMap!.Value, content),
				client.PendingWorldSeed!.Value);
			client.BindGameCore(core, FixedMathSharp.Fixed64.FromRaw(1));
			client.MarkWorldReady(world);

			PumpUntil(() => sentBadBegin && client.Status == ClientConnectionStatus.Disconnected,
				new ManagerNode(fakeServer), client);
			Assert.Equal(ConnectionRejection.SynchronizationFailed, client.Rejection);
			Assert.IsType<System.IO.InvalidDataException>(client.SynchronizationError);
		}
		finally
		{
			fakeServer.Stop();
		}
	}

	private sealed class ManagerNode(LiteNetLib.NetManager manager) : INetNode
	{
		public void PollEvents() => manager.PollEvents();
		public void Dispose() { }
	}
}