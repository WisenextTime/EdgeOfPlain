using System;
using System.Collections.Generic;

namespace EdgeOfPlain.Core.Game.Systems;

public static class SystemRegistry
{
	private static readonly List<IQueueSystem> _queues = [];
	private static readonly List<IFrameSystem> _frameSystems = [];

	public static bool IsSealed { get; private set; }

	public static int QueueCount => _queues.Count;

	public static int FrameSystemCount => _frameSystems.Count;

	public static IReadOnlyList<IQueueSystem> Queues => _queues;

	public static IReadOnlyList<IFrameSystem> FrameSystems => _frameSystems;

	internal static void RegisterQueue(IQueueSystem queue)
	{
		ArgumentNullException.ThrowIfNull(queue);
		ThrowIfSealed();

		if (_queues.Contains(queue))
			throw new InvalidOperationException($"Queue '{queue.GetType().FullName}' is already registered.");

		_queues.Add(queue);
	}

	internal static bool TryUnregisterQueue(IQueueSystem queue)
	{
		ArgumentNullException.ThrowIfNull(queue);
		return _queues.Remove(queue);
	}

	internal static void RegisterFrameSystem(IFrameSystem system)
	{
		ArgumentNullException.ThrowIfNull(system);
		ThrowIfSealed();

		if (_frameSystems.Contains(system))
			throw new InvalidOperationException($"Frame system '{system.GetType().FullName}' is already registered.");

		_frameSystems.Add(system);
	}

	internal static bool TryUnregisterFrameSystem(IFrameSystem system)
	{
		ArgumentNullException.ThrowIfNull(system);
		return _frameSystems.Remove(system);
	}

	public static void Seal()
	{
		IsSealed = true;
	}

	internal static void Reset()
	{
		_queues.Clear();
		_frameSystems.Clear();
		IsSealed = false;
	}

	private static void ThrowIfSealed()
	{
		if (IsSealed) throw new InvalidOperationException("System registry is already sealed.");
	}
}
