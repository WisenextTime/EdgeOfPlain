using System;
using System.Numerics;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Core.Framework.Graphics;
using SFML.System;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class GameContextTests : IDisposable
{
	private readonly UiFonts _fonts = new();
	private readonly FakeRenderTarget _target = new() { Size = new Vector2u(640, 480) };
	private readonly FakeUiSurface _ui = new(new Vector2u(640, 480));
	private readonly FakeGameWindow _window = new();
	private readonly ClientContext _context;

	public GameContextTests() => _context = new ClientContext(_window, _fonts, _target, _ui);

	public void Dispose()
	{
		_context.Dispose();
		_fonts.Dispose();
	}

	[Fact]
	public void WorldCameraStartsFromWindowCamera()
	{
		Assert.Equal(_window.Camera, _context.WorldCamera.Current);
		Assert.Equal(_window.Camera, _context.WorldCamera.Previous);
	}

	[Fact]
	public void WorldCameraInterpolatesBetweenPushes()
	{
		var from = new Camera2D(new Vector2(0, 0));
		var to = new Camera2D(new Vector2(100, 0), 2f);

		_context.WorldCamera.Reset(from);
		_context.WorldCamera.Push(to);

		Assert.Equal(from, _context.WorldCamera.Previous);
		Assert.Equal(to, _context.WorldCamera.Current);

		var half = _context.WorldCamera.Evaluate(0.5f);
		Assert.Equal(new Vector2(50, 0), half.Position);
		Assert.Equal(1.5f, half.Zoom, 3);
	}

	[Fact]
	public void ExitClosesTheAttachedWindow()
	{
		Assert.True(_window.IsOpen);

		_context.Exit();

		Assert.False(_window.IsOpen);
	}
}
