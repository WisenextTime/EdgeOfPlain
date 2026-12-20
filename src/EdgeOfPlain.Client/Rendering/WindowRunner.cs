using System;
using System.Threading;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Client.Rendering;

public sealed class WindowRunner
{
	private static readonly TimeSpan _eventPumpTimeout = TimeSpan.FromMilliseconds(200);

	public WindowRunner(EventBus? events = null)
	{
		Events = events ?? new EventBus();
		Scenes = new SceneManager(Events);
	}

	public EventBus Events { get; }

	public SceneManager Scenes { get; }

	public InputState Input { get; } = new();

	public GameLoop Loop { get; private set; } = null!;

	public ColorF ClearColor { get; set; } = ColorF.Black;

	public bool PumpsEventsInLoop { get; set; } = true;

	public Func<ITimeSource> TimeSourceFactory { get; set; } = static () => new StopwatchTimeSource();

	public void Run(IGameWindow window, IScene initialScene)
	{
		ArgumentNullException.ThrowIfNull(window);
		ArgumentNullException.ThrowIfNull(initialScene);

		Loop = new GameLoop(TimeSourceFactory());
		Scenes.Attach(window);
		Scenes.Push(initialScene);
		var previousSize = window.Size;

		try
		{
			while (window.IsOpen)
			{
				Input.BeginFrame();

				if (PumpsEventsInLoop)
				{
					window.PollEvents();
					Input.ApplyPending();
				}

				var size = window.Size;
				if (size != previousSize)
				{
					Events.Publish(new WindowResizedEvent(previousSize, size));
					previousSize = size;
				}

				Loop.BeginFrame();

				Scenes.HandleInput(Input);
				if (!window.IsOpen) break;

				while (Loop.TryStep(out var time))
				{
					Scenes.Update(time, Input);
					if (!window.IsOpen) break;
				}
				if (!window.IsOpen) break;

				window.Clear(ClearColor);
				Scenes.Draw(Loop.RenderTime);
				window.Present();
			}

			LogUtils.Logger<WindowRunner>().LogInformation("Game loop exited.");
		}
		catch (Exception e)
		{
			LogUtils.Logger<WindowRunner>().LogError("{Error}", e.ToString());
			throw;
		}
		finally
		{
			Scenes.ClearImmediate();
		}
	}

	public void RunWithEventPump(IGameWindow window, IScene initialScene)
	{
		ArgumentNullException.ThrowIfNull(window);
		ArgumentNullException.ThrowIfNull(initialScene);

		Exception? failure = null;
		var completed = 0;

		window.DeactivateContext();

		var game = new Thread(() =>
		{
			try
			{
				window.ActivateContext();
				Run(window, initialScene);
			}
			catch (Exception e)
			{
				failure = e;
			}
			finally
			{
				Volatile.Write(ref completed, 1);
			}
		})
		{
			IsBackground = true,
			Name = "game-loop",
		};
		game.Start();
		while (window.IsOpen && Volatile.Read(ref completed) == 0) window.WaitForEvents(_eventPumpTimeout);
		game.Join();

		if (failure is not null) throw new AggregateException("The game loop terminated with an error.", failure);
	}
}
