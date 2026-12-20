using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EdgeOfPlain.Net.Synchronization;
using LiteNetLib;
using LiteNetLib.Utils;

namespace EdgeOfPlain.Net.Server;

internal sealed class ServerSyncCoordinator
{
	private readonly BattleRoom _room;
	private readonly NetworkOptions _options;
	private readonly Func<long> _getNextTick;
	private readonly Func<int> _getSynchronizingPlayerCount;
	private readonly Func<int, NetPeer?> _findActivePeer;
	private readonly Func<NetPeer, bool> _hasPeer;
	private readonly Action<NetDataWriter> _broadcast;
	private readonly Action<ConnectionRejection, Exception> _closeRoom;
	private readonly Action _resetTurnTimer;

	private long _sequence;
	private SynchronizationSession? _session;

	public ServerSyncCoordinator(
		BattleRoom room,
		NetworkOptions options,
		Func<long> getNextTick,
		Func<int> getSynchronizingPlayerCount,
		Func<int, NetPeer?> findActivePeer,
		Func<NetPeer, bool> hasPeer,
		Action<NetDataWriter> broadcast,
		Action<ConnectionRejection, Exception> closeRoom,
		Action resetTurnTimer)
	{
		_room = room;
		_options = options;
		_getNextTick = getNextTick;
		_getSynchronizingPlayerCount = getSynchronizingPlayerCount;
		_findActivePeer = findActivePeer;
		_hasPeer = hasPeer;
		_broadcast = broadcast;
		_closeRoom = closeRoom;
		_resetTurnTimer = resetTurnTimer;
	}

	public bool IsActive => _session is not null;

	public Task BeginSynchronizeAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (_room.State != BattleRoomState.Running || _session is not null || _room.AdministratorId is not { } administrator)
			throw new InvalidOperationException("A running room with an administrator is required.");
		var peer = _findActivePeer(administrator)
		           ?? throw new InvalidOperationException("The administrator is not connected.");
		var session = new SynchronizationSession(++_sequence, _getNextTick() - 1,
			peer, _options.TimeProvider.GetTimestamp(), cancellationToken);
		_session = session;
		_room.State = BattleRoomState.Synchronizing;
		var writer = SynchronizationProtocol.Control(TurnMessage.Pause, session.Id);
		writer.Put(session.Tick);
		writer.Put(administrator);
		_broadcast(writer);
		return session.Completion.Task;
	}

	public bool CanReceivePausedSubmission(NetPeer peer)
		=> _session is { } session && !session.Paused.Contains(peer);

	public bool TryHandleMessage(NetPeer peer, TurnMessage message, NetDataReader reader)
	{
		if (message is not (TurnMessage.Paused or TurnMessage.SnapshotBegin or TurnMessage.SnapshotChunk
		    or TurnMessage.SnapshotApplied or TurnMessage.SynchronizationFailed)) return false;

		var id = SynchronizationProtocol.ReadId(reader);
		TurnProtocol.Require(_session is not null && _hasPeer(peer) && id == _session.Id);
		var session = _session!;
		switch (message)
		{
			case TurnMessage.Paused:
				TurnProtocol.RequireEnd(reader);
				TurnProtocol.Require(session.Phase == SynchronizationPhase.Pausing && session.Paused.Add(peer));
				if (session.Paused.Count == _getSynchronizingPlayerCount())
				{
					session.Phase = SynchronizationPhase.Receiving;
					session.Administrator.Send(SynchronizationProtocol.Control(TurnMessage.RequestSnapshot, id),
						TurnProtocol.Channel, TurnProtocol.Delivery);
				}
				break;
			case TurnMessage.SnapshotBegin:
				TurnProtocol.Require(Equals(peer, session.Administrator) && session is
					{ Phase: SynchronizationPhase.Receiving, Incoming: null, Validation: null });
				try
				{
					session.Incoming = new SnapshotReception(reader, _room.Options.MaxSnapshotBytes);
				}
				catch (Exception exception) when (TurnProtocol.IsPacketException(exception))
				{
					_closeRoom(ConnectionRejection.SynchronizationFailed, exception);
				}
				break;
			case TurnMessage.SnapshotChunk:
				TurnProtocol.Require(Equals(peer, session.Administrator) && session is
					{ Phase: SynchronizationPhase.Receiving, Incoming: not null, Validation: null });
				try
				{
					if (session.Incoming!.Append(reader))
						session.Validation = session.Incoming.CompleteAsync(session.Cancellation.Token);
				}
				catch (Exception exception) when (TurnProtocol.IsPacketException(exception))
				{
					_closeRoom(ConnectionRejection.SynchronizationFailed, exception);
				}
				break;
			case TurnMessage.SnapshotApplied:
				TurnProtocol.RequireEnd(reader);
				TurnProtocol.Require(session is { Phase: SynchronizationPhase.Applying, Outgoing: null } &&
				                     session.Applied.Add(peer));
				if (session.Applied.Count == _getSynchronizingPlayerCount()) ResumeRoom(session);
				break;
			case TurnMessage.SynchronizationFailed:
				TurnProtocol.RequireEnd(reader);
				_closeRoom(ConnectionRejection.SynchronizationFailed, new InvalidOperationException("A client could not synchronize."));
				break;
		}
		return true;
	}

	public void Poll()
	{
		if (_session is not { } session) return;
		if (session.Cancellation.IsCancellationRequested)
		{
			_closeRoom(ConnectionRejection.SynchronizationFailed, new OperationCanceledException(session.Cancellation.Token));
			return;
		}
		if (_options.TimeProvider.GetElapsedTime(session.Started) >= _options.SynchronizationTimeout)
		{
			_closeRoom(ConnectionRejection.SynchronizationTimeout, new TimeoutException("World synchronization timed out."));
			return;
		}
		try
		{
			if (session.Validation is { IsCompleted: true } task)
			{
				var bytes = task.GetAwaiter().GetResult();
				session.Validation = null;
				session.Incoming = null;
				session.Outgoing = SnapshotTransmission.Create(session.Id, bytes, _room.Options.MaxSnapshotBytes);
				session.Phase = SynchronizationPhase.Applying;
				_broadcast(session.Outgoing.Begin());
			}
			if (session.Outgoing is { } outgoing && outgoing.SendChunks(_broadcast)) session.Outgoing = null;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_closeRoom(ConnectionRejection.SynchronizationFailed, exception);
		}
	}

	public void Abort(Exception failure)
	{
		if (_session is not { } session) return;
		_session = null;
		if (session.Cancellation.IsCancellationRequested)
			session.Completion.TrySetCanceled(session.Cancellation.Token);
		else session.Completion.TrySetException(failure);
		session.Cancellation.Cancel();
		SynchronizationProtocol.Observe(session.Validation);
		session.Cancellation.Dispose();
	}

	private void ResumeRoom(SynchronizationSession session)
	{
		var writer = SynchronizationProtocol.Control(TurnMessage.Resume, session.Id);
		writer.Put(_getNextTick());
		_broadcast(writer);
		_room.State = BattleRoomState.Running;
		_resetTurnTimer();
		_session = null;
		session.Completion.TrySetResult();
		session.Cancellation.Dispose();
	}

	private enum SynchronizationPhase { Pausing, Receiving, Applying }

	private sealed class SynchronizationSession(long id, long tick, NetPeer administrator, long started, CancellationToken token)
	{
		public long Id { get; } = id;
		public long Tick { get; } = tick;
		public long Started { get; } = started;
		public NetPeer Administrator { get; } = administrator;
		public CancellationTokenSource Cancellation { get; } = CancellationTokenSource.CreateLinkedTokenSource(token);
		public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public HashSet<NetPeer> Paused { get; } = [];
		public HashSet<NetPeer> Applied { get; } = [];
		public SynchronizationPhase Phase { get; set; }
		public SnapshotReception? Incoming { get; set; }
		public Task<byte[]>? Validation { get; set; }
		public SnapshotTransmission? Outgoing { get; set; }
	}
}
