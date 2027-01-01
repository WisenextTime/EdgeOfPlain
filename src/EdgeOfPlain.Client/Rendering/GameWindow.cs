using System;
using System.Drawing;
using System.Numerics;
using System.Threading;
using EdgeOfPlain.Core.Framework.Graphics;
using SFML.Graphics;
using SFML.System;
using SFML.Window;

using SfColor = SFML.Graphics.Color;

namespace EdgeOfPlain.Client.Rendering;

/// <summary>
/// Wraps an SFML <see cref="RenderWindow"/> with explicit thread ownership:
/// the constructing owner thread exclusively calls <see cref="PollEvents"/>, <see cref="WaitForEvents"/>,
/// and native <c>_window.Close()</c>, while the rendering thread owns the OpenGL context during
/// <see cref="WindowRunner.RunWithEventPump"/>.
/// </summary>
public sealed class GameWindow : IGameWindow, IDisposable
{
	private readonly RenderWindow _window;
	private readonly View _view = new();
	private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;
	private readonly Lock _stateGate = new();
	private volatile bool _closeRequested;
	private Size _size;
	private Rectangle _viewport;
	private bool _viewportDirty;
	private bool _viewportIsFull = true;
	private Camera2D? _camera;

	public GameWindow(uint width, uint height, string title)
	{
		var contextSettings = new ContextSettings(
			24,
			8,
			0,
			3,
			3,
			ContextSettings.Attribute.Default,
			false);

		_window = new RenderWindow(
			new VideoMode(new Vector2u(width, height)),
			title,
			Styles.Titlebar | Styles.Close,
			State.Windowed,
			contextSettings);
		_window.SetFramerateLimit(60);
		_window.Closed += (_, _) => _closeRequested = true;

		_window.Resized += (_, e) =>
		{
			lock (_stateGate)
			{
				_size = new Size((int)e.Size.X, (int)e.Size.Y);
				if (_viewportIsFull)
					_viewport = new Rectangle(0, 0, _size.Width, _size.Height);
				_viewportDirty = true;
			}
		};

		_window.KeyPressed += (_, e) => KeyPressed?.Invoke(e.Code);
		_window.KeyReleased += (_, e) => KeyReleased?.Invoke(e.Code);
		_window.MouseButtonPressed += (_, e) => MouseButtonPressed?.Invoke(e.Button);
		_window.MouseButtonReleased += (_, e) => MouseButtonReleased?.Invoke(e.Button);
		_window.MouseMoved += (_, e) => MouseMoved?.Invoke(e.Position.X, e.Position.Y);
		_window.MouseWheelScrolled += (_, e) => MouseWheelScrolled?.Invoke(e.Delta);
		_window.LostFocus += (_, _) => FocusLost?.Invoke();

		_size = new Size((int)width, (int)height);
		_viewport = new Rectangle(0, 0, (int)width, (int)height);
		ApplyView();
	}

	public event Action<Keyboard.Key>? KeyPressed;

	public event Action<Keyboard.Key>? KeyReleased;

	public event Action<Mouse.Button>? MouseButtonPressed;

	public event Action<Mouse.Button>? MouseButtonReleased;

	public event Action<float, float>? MouseMoved;

	public event Action<float>? MouseWheelScrolled;

	public event Action? FocusLost;

	public IRenderTarget Target => _window;

	public bool IsOpen => !_closeRequested && _window.IsOpen;

	public Size Size
	{
		get
		{
			lock (_stateGate) return _size;
		}
	}

	public Rectangle Viewport
	{
		get
		{
			lock (_stateGate) return _viewport;
		}
		set
		{
			lock (_stateGate)
			{
				_viewport = value;
				_viewportIsFull = value is { X: 0, Y: 0 } && value.Width == _size.Width && value.Height == _size.Height;
				_viewportDirty = false;
			}
			ApplyView();
		}
	}

	public Camera2D Camera
	{
		get => _camera ?? PixelSpaceCamera();
		set
		{
			_camera = value;
			ApplyView();
		}
	}

	public void ResetCamera()
	{
		_camera = null;
		ApplyView();
	}

	public void PollEvents()
	{
		EnsureOwnerThread();
		if (_closeRequested)
		{
			if (_window.IsOpen) _window.Close();
			return;
		}

		_window.DispatchEvents();
	}

	public void WaitForEvents(TimeSpan timeout)
	{
		EnsureOwnerThread();
		if (_closeRequested) return;

		_window.WaitAndDispatchEvents(
			timeout <= TimeSpan.Zero ? Time.Zero : Time.FromSeconds((float)timeout.TotalSeconds));
	}

	public void ActivateContext()
	{
		if (_window.SetActive(true)) return;

		throw new InvalidOperationException(
			"Failed to activate the OpenGL context on this thread. " +
			"The thread that created the window is most likely still holding it: call DeactivateContext() there first.");
	}

	public void DeactivateContext() => _window.SetActive(false);

	public void Clear(ColorF color)
	{
		bool applyView;
		lock (_stateGate)
		{
			applyView = _viewportDirty;
			_viewportDirty = false;
		}

		if (applyView) ApplyView();

		_window.Clear(new SfColor(color.R, color.G, color.B, color.A));
	}

	public void Present() => _window.Display();

	public void Close()
	{
		_closeRequested = true;
		if (Environment.CurrentManagedThreadId == _ownerThreadId && _window.IsOpen)
			_window.Close();
	}

	public void Dispose()
	{
		_view.Dispose();
		_window.Dispose();
	}

	private void EnsureOwnerThread()
	{
		if (Environment.CurrentManagedThreadId != _ownerThreadId)
			throw new InvalidOperationException("Window events must be pumped on the owner thread.");
	}

	private Camera2D PixelSpaceCamera()
	{
		var size = Size;
		return new Camera2D(new Vector2(size.Width / 2f, size.Height / 2f));
	}

	private void ApplyView()
	{
		Size size;
		Rectangle viewport;
		lock (_stateGate)
		{
			size = _size;
			viewport = _viewport;
		}

		if (size.Width <= 0 || size.Height <= 0) return;

		var camera = Camera;
		var worldSize = camera.WorldSize(new Vector2(size.Width, size.Height));

		_view.Center = new Vector2f(camera.Position.X, camera.Position.Y);
		_view.Size = new Vector2f(worldSize.X, worldSize.Y);
		_view.Rotation = Angle.FromRadians(camera.Rotation);
		_view.Viewport = new FloatRect(
			new Vector2f((float)viewport.X / size.Width, (float)viewport.Y / size.Height),
			new Vector2f((float)viewport.Width / size.Width, (float)viewport.Height / size.Height));
		_window.SetView(_view);
	}
}