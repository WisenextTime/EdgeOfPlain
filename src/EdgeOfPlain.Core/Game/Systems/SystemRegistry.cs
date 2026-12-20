using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Systems;

public sealed record FrameSystemEntry(object Key, Func<GameWorld, IFrameSystem> Factory);

public sealed class SystemRegistry
{
	private readonly List<IQueueSystem> _queues = [];
	private readonly List<FrameSystemEntry> _frameSystems = [];
	private readonly List<IEntityLifecycleListener> _lifecycleListeners = [];
	private readonly List<IWorldSnapshotParticipant> _snapshotParticipants = [];

	public int Version { get; private set; }

	public bool IsSealed { get; private set; }

	public int QueueCount => _queues.Count;

	public int FrameSystemCount => _frameSystems.Count;

	public int LifecycleListenerCount => _lifecycleListeners.Count;

	public IReadOnlyList<IQueueSystem> Queues => _queues;

	public IReadOnlyList<FrameSystemEntry> FrameSystemEntries => _frameSystems;

	public IReadOnlyList<IEntityLifecycleListener> LifecycleListeners => _lifecycleListeners;

	public IReadOnlyList<IWorldSnapshotParticipant> SnapshotParticipants => _snapshotParticipants;

	public void RegisterQueue(IQueueSystem queue)
	{
		ArgumentNullException.ThrowIfNull(queue);
		ThrowIfSealed();

		if (_queues.Contains(queue))
			throw new InvalidOperationException($"Queue '{queue.GetType().FullName}' is already registered.");

		_queues.Add(queue);
	}

	internal bool TryUnregisterQueue(IQueueSystem queue)
	{
		ArgumentNullException.ThrowIfNull(queue);
		ThrowIfSealed();
		return _queues.Remove(queue);
	}

	public void RegisterFrameSystem(IFrameSystem system)
	{
		ArgumentNullException.ThrowIfNull(system);
		ThrowIfSealed();

		if (_frameSystems.Exists(entry => ReferenceEquals(entry.Key, system)))
			throw new InvalidOperationException($"Frame system '{system.GetType().FullName}' is already registered.");

		_frameSystems.Add(new FrameSystemEntry(system, _ => system));
		Version++;
	}

	public object RegisterFrameSystem(Func<GameWorld, IFrameSystem> factory)
	{
		ArgumentNullException.ThrowIfNull(factory);
		ThrowIfSealed();

		var key = new object();
		_frameSystems.Add(new FrameSystemEntry(key, factory));
		Version++;
		return key;
	}

	internal bool TryUnregisterFrameSystem(object key)
	{
		ArgumentNullException.ThrowIfNull(key);
		ThrowIfSealed();
		var index = _frameSystems.FindIndex(entry => ReferenceEquals(entry.Key, key));
		if (index < 0) return false;

		_frameSystems.RemoveAt(index);
		Version++;
		return true;
	}

	public void RegisterLifecycleListener(IEntityLifecycleListener listener)
	{
		ArgumentNullException.ThrowIfNull(listener);
		ThrowIfSealed();

		if (_lifecycleListeners.Contains(listener))
			throw new InvalidOperationException(
				$"Entity lifecycle listener '{listener.GetType().FullName}' is already registered.");

		_lifecycleListeners.Add(listener);
	}

	internal bool TryUnregisterLifecycleListener(IEntityLifecycleListener listener)
	{
		ArgumentNullException.ThrowIfNull(listener);
		ThrowIfSealed();
		return _lifecycleListeners.Remove(listener);
	}

	public void RegisterSnapshotParticipant(IWorldSnapshotParticipant participant)
	{
		ArgumentNullException.ThrowIfNull(participant);
		ThrowIfSealed();

		if (_snapshotParticipants.Exists(p => string.Equals(p.SectionId, participant.SectionId, StringComparison.Ordinal)))
			throw new InvalidOperationException(
				$"Snapshot participant '{participant.SectionId}' is already registered.");

		_snapshotParticipants.Add(participant);
	}

	internal bool TryUnregisterSnapshotParticipant(IWorldSnapshotParticipant participant)
	{
		ArgumentNullException.ThrowIfNull(participant);
		ThrowIfSealed();
		return _snapshotParticipants.Remove(participant);
	}

	public void Seal()
	{
		IsSealed = true;
	}

	private void ThrowIfSealed()
	{
		if (IsSealed) throw new InvalidOperationException("System registry is already sealed.");
	}
}
