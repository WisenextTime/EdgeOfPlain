using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class WindowRunnerTests
{
	[Fact]
	public void RunWithEventPumpKeepsEventsAndCloseOnOwnerThreadWhenSceneCloses()
	{
		var ownerThreadId = Environment.CurrentManagedThreadId;
		var window = new ThreadCheckingGameWindow(ownerThreadId);
		var runner = new WindowRunner();
		var scene = new ClosingAfterFramesScene(framesBeforeClose: 3, resizeEachFrame: true);

		runner.RunWithEventPump(window, scene);

		Assert.Equal(0, window.PollEventCalls);
		Assert.Equal([ownerThreadId], window.WaitThreadIds);
		Assert.True(window.NativeClosedOnOwnerThread);
		Assert.NotNull(window.GameThreadId);
		Assert.NotEqual(ownerThreadId, window.GameThreadId!.Value);
		Assert.Equal(window.GameThreadId, window.ActivatedThreadId);
		Assert.Equal(window.GameThreadId, window.LastDeactivatedThreadId);
		Assert.True(window.DeactivatedBeforeOwnerClose);
		Assert.False(window.IsOpen);
	}

	[Fact]
	public void RunWithEventPumpHandlesOwnerThreadCloseEventWithoutCrossThreadClose()
	{
		var ownerThreadId = Environment.CurrentManagedThreadId;
		var window = new ThreadCheckingGameWindow(ownerThreadId)
		{
			CloseOnWaitCall = 2,
		};
		var runner = new WindowRunner();
		var scene = new ClosingAfterFramesScene(framesBeforeClose: int.MaxValue, resizeEachFrame: true);

		runner.RunWithEventPump(window, scene);

		Assert.Equal(0, window.PollEventCalls);
		Assert.True(window.NativeClosedOnOwnerThread);
		Assert.True(window.DeactivatedBeforeOwnerClose);
		Assert.False(window.IsOpen);
	}

	private sealed class ClosingAfterFramesScene(int framesBeforeClose, bool resizeEachFrame, bool allowSwap = true) : Scene
	{
		private SceneContext? _context;
		private int _frames;
		private bool _swapped;

		public override void Enter(SceneContext context) => _context = context;

		public override void Draw(RenderTime time)
		{
			_frames++;
			if (resizeEachFrame && _context?.Window is ThreadCheckingGameWindow checking)
				checking.SimulateResize(new Size(640 + _frames * 10, 480 + _frames * 5));

			if (allowSwap && !_swapped && _frames == 1)
			{
				_swapped = true;
				_context?.Scenes.Replace(new ClosingAfterFramesScene(framesBeforeClose - 1, resizeEachFrame, allowSwap: false));
				return;
			}

			if (_frames >= framesBeforeClose)
				_context?.Window?.Close();
		}
	}

	private sealed class ThreadCheckingGameWindow(int ownerThreadId) : IGameWindow
	{
		private readonly HashSet<int> _waitThreadIds = [];
		private readonly Lock _gate = new();
		private volatile bool _closeRequested;
		private volatile bool _nativeOpen = true;
		private Size _size = new(640, 480);
		private int _waitCalls;
		private int _contextDeactivatedOnGameThread;

		public int CloseOnWaitCall { get; init; } = int.MaxValue;
		public int PollEventCalls;
		public int? GameThreadId { get; private set; }
		public int? ActivatedThreadId { get; private set; }
		public int? LastDeactivatedThreadId { get; private set; }
		public bool NativeClosedOnOwnerThread { get; private set; }
		public bool DeactivatedBeforeOwnerClose { get; private set; }

		public IReadOnlyCollection<int> WaitThreadIds
		{
			get
			{
				lock (_gate) return [.. _waitThreadIds];
			}
		}

		public bool IsOpen => !_closeRequested && _nativeOpen;

		public Size Size
		{
			get
			{
				lock (_gate) return _size;
			}
		}

		public Rectangle Viewport { get; set; } = new(0, 0, 640, 480);
		public Camera2D Camera { get; set; } = new(new(320, 240));
		public void ResetCamera() { }

		public void SimulateResize(Size size)
		{
			lock (_gate) _size = size;
		}

		public void PollEvents()
		{
			Interlocked.Increment(ref PollEventCalls);
			Assert.Equal(ownerThreadId, Environment.CurrentManagedThreadId);
		}

		public void WaitForEvents(TimeSpan timeout)
		{
			Assert.Equal(ownerThreadId, Environment.CurrentManagedThreadId);
			lock (_gate) _waitThreadIds.Add(Environment.CurrentManagedThreadId);

			var call = Interlocked.Increment(ref _waitCalls);
			if (call >= CloseOnWaitCall)
			{
				_closeRequested = true;
				return;
			}

			Thread.Sleep(5);
		}

		public void ActivateContext()
		{
			ActivatedThreadId = Environment.CurrentManagedThreadId;
			GameThreadId = Environment.CurrentManagedThreadId;
		}

		public void DeactivateContext()
		{
			LastDeactivatedThreadId = Environment.CurrentManagedThreadId;
			if (Environment.CurrentManagedThreadId != ownerThreadId)
				Volatile.Write(ref _contextDeactivatedOnGameThread, 1);
		}

		public void Clear(ColorF color) => Assert.Equal(GameThreadId, Environment.CurrentManagedThreadId);
		public void Present() => Assert.Equal(GameThreadId, Environment.CurrentManagedThreadId);

		public void Close()
		{
			_closeRequested = true;
			if (Environment.CurrentManagedThreadId == ownerThreadId && _nativeOpen)
			{
				DeactivatedBeforeOwnerClose = Volatile.Read(ref _contextDeactivatedOnGameThread) == 1;
				_nativeOpen = false;
				NativeClosedOnOwnerThread = true;
			}
		}
	}
}
