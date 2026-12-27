using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Net.Synchronization;
using FixedMathSharp;
using LiteNetLib.Utils;

namespace EdgeOfPlain.Net.Client;

internal sealed class ClientSyncController
{
	private readonly GameContent _content;
	private readonly BattleRoom _room;
	private readonly NetworkOptions _options;
	private readonly Queue<TurnFrame> _frames;
	private readonly Func<int?> _getPlayerId;
	private readonly Func<long> _getAppliedTick;
	private readonly Action<long> _setAppliedTick;
	private readonly Func<long> _getNextFrameTick;
	private readonly Action<NetDataWriter> _send;
	private readonly Action<ConnectionRejection> _failConnection;

	private GameCore? _boundCore;
	private Fixed64 _fixedStep;
	private long? _synchronizationId;
	private CancellationTokenSource? _snapshotCancellation;
	private Task<SnapshotTransmission>? _capture;
	private Task<GameSnapshot>? _restore;
	private SnapshotTransmission? _outgoingSnapshot;
	private SnapshotReception? _incomingSnapshot;
	private bool _snapshotApplied;
	private long _synchronizationStarted;

	public ClientSyncController(
		GameContent content,
		BattleRoom room,
		NetworkOptions options,
		Queue<TurnFrame> frames,
		Func<int?> getPlayerId,
		Func<long> getAppliedTick,
		Action<long> setAppliedTick,
		Func<long> getNextFrameTick,
		Action<NetDataWriter> send,
		Action<ConnectionRejection> failConnection)
	{
		_content = content;
		_room = room;
		_options = options;
		_frames = frames;
		_getPlayerId = getPlayerId;
		_getAppliedTick = getAppliedTick;
		_setAppliedTick = setAppliedTick;
		_getNextFrameTick = getNextFrameTick;
		_send = send;
		_failConnection = failConnection;
	}

	public GameCore? BoundCore => _boundCore;

	public bool IsSynchronizing => _room.State == BattleRoomState.Synchronizing;

	public Exception? SynchronizationError { get; private set; }

	public event Action? Synchronized;

	public void BindGameCore(GameCore core, Fixed64 fixedStep)
	{
		ArgumentNullException.ThrowIfNull(core);
		if (IsSynchronizing) throw new InvalidOperationException("Cannot replace the game during synchronization.");
		if (fixedStep <= Fixed64.Zero) throw new ArgumentOutOfRangeException(nameof(fixedStep));
		_boundCore = core;
		_fixedStep = fixedStep;
		SyncPlayers();
	}

	public void SyncPlayers()
	{
		if (_boundCore is null) return;
		foreach (var player in _room.Players)
		{
			var data = _boundCore.GetOrCreatePlayer(player.Id);
			data.Team = player.Team;
			data.FactionId = player.FactionId;
		}
	}

	public void PauseBoundCore() => _boundCore?.Pause();

	public bool TryHandleMessage(TurnMessage message, NetDataReader reader)
	{
		if (message is not (TurnMessage.Pause or TurnMessage.RequestSnapshot or TurnMessage.SnapshotBegin
		    or TurnMessage.SnapshotChunk or TurnMessage.Resume)) return false;

		var id = SynchronizationProtocol.ReadId(reader);
		try
		{
			if (message == TurnMessage.Pause)
			{
				TurnProtocol.Require(_room.State == BattleRoomState.Running && _synchronizationId is null && id > 0 && _boundCore is not null);
				TurnProtocol.Require(reader.AvailableBytes == sizeof(long) + sizeof(int));
				var tick = reader.GetLong();
				var administrator = reader.GetInt();
				TurnProtocol.Require(administrator == _room.AdministratorId && _getAppliedTick() <= tick);
				_room.State = BattleRoomState.Synchronizing;
				_synchronizationId = id;
				_synchronizationStarted = _options.TimeProvider.GetTimestamp();
				_snapshotCancellation = new CancellationTokenSource();
				SynchronizationError = null;
				while (_getAppliedTick() < tick)
				{
					var applied = _getAppliedTick();
					TurnProtocol.Require(_frames.TryPeek(out var frame) && frame.Tick == applied + 1);
					NetworkCommands.Enqueue(frame, _boundCore!, _content);
					_boundCore!.Step(_fixedStep);
					_frames.Dequeue();
					_setAppliedTick(applied + 1);
				}
				TurnProtocol.Require(_getNextFrameTick() == tick + 1 && _frames.Count == 0);
				_boundCore!.Pause();
				_send(SynchronizationProtocol.Control(TurnMessage.Paused, id));
				return true;
			}

			TurnProtocol.Require(IsSynchronizing && id == _synchronizationId);
			switch (message)
			{
				case TurnMessage.RequestSnapshot:
					TurnProtocol.RequireEnd(reader);
					TurnProtocol.Require(_getPlayerId() == _room.AdministratorId && _capture is null && _outgoingSnapshot is null);
					_capture = CaptureForSendAsync(id, _snapshotCancellation!.Token);
					break;
				case TurnMessage.SnapshotBegin:
					TurnProtocol.Require(_incomingSnapshot is null && _restore is null && !_snapshotApplied);
					_incomingSnapshot = new SnapshotReception(reader, _room.Options.MaxSnapshotBytes);
					break;
				case TurnMessage.SnapshotChunk:
					TurnProtocol.Require(_incomingSnapshot is not null && _restore is null);
					if (_incomingSnapshot!.Append(reader))
						_restore = PrepareSnapshotAsync(_incomingSnapshot, _content, _snapshotCancellation!.Token);
					break;
				case TurnMessage.Resume:
					TurnProtocol.Require(reader.AvailableBytes == sizeof(long) && _snapshotApplied);
					TurnProtocol.Require(reader.GetLong() == _getAppliedTick() + 1);
					Cancel();
					_boundCore!.Resume();
					_room.State = BattleRoomState.Running;
					Synchronized?.Invoke();
					break;
			}
			return true;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			SynchronizationError = exception;
			_send(SynchronizationProtocol.Control(TurnMessage.SynchronizationFailed, id));
			_failConnection(ConnectionRejection.SynchronizationFailed);
			return true;
		}
	}

	public void Poll()
	{
		if (_synchronizationId is not { } id) return;
		if (_options.TimeProvider.GetElapsedTime(_synchronizationStarted) >= _options.SynchronizationTimeout)
		{
			SynchronizationError = new TimeoutException("World synchronization timed out.");
			_failConnection(ConnectionRejection.SynchronizationTimeout);
			return;
		}
		try
		{
			if (_capture is { IsCompleted: true } captured)
			{
				_outgoingSnapshot = captured.GetAwaiter().GetResult();
				_capture = null;
				_send(_outgoingSnapshot.Begin());
			}
			if (_outgoingSnapshot is { } outgoing && outgoing.SendChunks(_send)) _outgoingSnapshot = null;
			if (_restore is { IsCompleted: true } restored)
			{
				restored.GetAwaiter().GetResult().Apply(_boundCore!);
				_restore = null;
				_incomingSnapshot = null;
				_snapshotApplied = true;
				_send(SynchronizationProtocol.Control(TurnMessage.SnapshotApplied, id));
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			SynchronizationError = exception;
			_send(SynchronizationProtocol.Control(TurnMessage.SynchronizationFailed, id));
			_failConnection(ConnectionRejection.SynchronizationFailed);
		}
	}

	public void Cancel()
	{
		_snapshotCancellation?.Cancel();
		SynchronizationProtocol.Observe(_capture);
		SynchronizationProtocol.Observe(_restore);
		_snapshotCancellation?.Dispose();
		_snapshotCancellation = null;
		_capture = null;
		_restore = null;
		_outgoingSnapshot = null;
		_incomingSnapshot = null;
		_synchronizationId = null;
		_snapshotApplied = false;
	}

	private async Task<SnapshotTransmission> CaptureForSendAsync(long id, CancellationToken cancellationToken)
	{
		var bytes = await GameSnapshot.CaptureAsync(_boundCore!, cancellationToken).ConfigureAwait(false);
		return SnapshotTransmission.Create(id, bytes, _room.Options.MaxSnapshotBytes);
	}

	private static async Task<GameSnapshot> PrepareSnapshotAsync(
		SnapshotReception incoming,
		GameContent content,
		CancellationToken cancellationToken)
	{
		var bytes = await incoming.CompleteAsync(cancellationToken).ConfigureAwait(false);
		return await GameSnapshot.DecodeAsync(bytes, content, cancellationToken).ConfigureAwait(false);
	}
}
