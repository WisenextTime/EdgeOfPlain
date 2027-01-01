using System;
using System.Numerics;
using SFML.Graphics;
using SFML.System;

namespace EdgeOfPlain.Client.Rendering;

public sealed class UiSurface : IUiSurface, IDisposable
{
	public const uint LogicalWidth = 1280;
	public const uint LogicalHeight = 720;

	internal static readonly BlendMode PremultipliedAlpha = new(
		BlendMode.Factor.One,
		BlendMode.Factor.OneMinusSrcAlpha,
		BlendMode.Equation.Add,
		BlendMode.Factor.One,
		BlendMode.Factor.OneMinusSrcAlpha,
		BlendMode.Equation.Add);

	private RenderTexture _target;
	private Sprite _sprite;
	private readonly View _composeView = new();
	private Vector2u _windowSize;
	private float _scale = 1f;
	private Vector2 _offset;
	private bool _disposed;

	public UiSurface(Vector2u windowSize)
	{
		_target = CreateTarget();
		_windowSize = windowSize;
		RecalculateLayout(windowSize);
		_sprite = new Sprite(_target.Texture);
	}

	public RenderTexture TextureTarget => _target;

	public Vector2u Size => _target.Size;

	public Vector2 SizeF => new(Size.X, Size.Y);

	public float Scale => _scale;

	public Vector2 Offset => _offset;

	public bool Sync(Vector2u windowSize)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		if (windowSize.X == 0 || windowSize.Y == 0) return false;
		if (windowSize.X == _windowSize.X && windowSize.Y == _windowSize.Y) return false;

		_windowSize = windowSize;
		RecalculateLayout(windowSize);

		return false;
	}

	private void RecalculateLayout(Vector2u windowSize)
	{
		if (windowSize.X == 0 || windowSize.Y == 0)
		{
			_scale = 1f;
			_offset = default;
			return;
		}

		_scale = MathF.Min(
			windowSize.X / (float)LogicalWidth,
			windowSize.Y / (float)LogicalHeight);

		_offset = new Vector2(
			(windowSize.X - LogicalWidth * _scale) / 2f,
			(windowSize.Y - LogicalHeight * _scale) / 2f);
	}

	public Vector2 WindowToUi(Vector2 window)
	{
		if (_scale <= 0f) return window;

		return (window - _offset) / _scale;
	}

	public Vector2 UiToWindow(Vector2 ui) => ui * _scale + _offset;

	public void ClearTransparent() => _target.Clear(new Color(0, 0, 0, 0));

	public void Compose(IRenderTarget window)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		var windowSize = window.Size;
		if (windowSize.X == 0 || windowSize.Y == 0) return;

		Sync(windowSize);

		_target.Display();

		_composeView.Center = new Vector2f(windowSize.X / 2f, windowSize.Y / 2f);
		_composeView.Size = new Vector2f(windowSize.X, windowSize.Y);
		window.SetView(_composeView);

		_sprite.Texture = _target.Texture;
		_sprite.Position = new Vector2f(_offset.X, _offset.Y);
		_sprite.Scale = new Vector2f(_scale, _scale);
		_sprite.Color = Color.White;

		window.Draw(_sprite, new RenderStates(PremultipliedAlpha));
	}

	public void Dispose()
	{
		if (_disposed) return;

		_disposed = true;
		_sprite.Dispose();
		_target.Dispose();
		_composeView.Dispose();
	}

	private static RenderTexture CreateTarget()
	{
		var size = new Vector2u(LogicalWidth, LogicalHeight);
		var target = new RenderTexture(size)
		{
			Smooth = false,
		};

		target.Texture.Smooth = false;
		target.Texture.Repeated = false;
		using var initialView = new View(
			new Vector2f(size.X / 2f, size.Y / 2f),
			new Vector2f(size.X, size.Y));
		target.SetView(initialView);

		return target;
	}
		
	public bool IsSrgb => _target.IsSrgb;

	public View DefaultView => _target.DefaultView;

	public View GetView() => _target.GetView();

	public void SetView(View view) => _target.SetView(view);

	public IntRect GetViewport(View view) => _target.GetViewport(view);

	public IntRect GetScissor(View view) => _target.GetScissor(view);

	public Vector2f MapPixelToCoords(Vector2i point) => _target.MapPixelToCoords(point);

	public Vector2f MapPixelToCoords(Vector2i point, View view) => _target.MapPixelToCoords(point, view);

	public Vector2i MapCoordsToPixel(Vector2f point) => _target.MapCoordsToPixel(point);

	public Vector2i MapCoordsToPixel(Vector2f point, View view) => _target.MapCoordsToPixel(point, view);

	public void Clear() => _target.Clear();

	public void Clear(Color color) => _target.Clear(color);

	public void Clear(Color color, StencilValue stencilValue) => _target.Clear(color, stencilValue);

	public void ClearStencil(StencilValue stencilValue) => _target.ClearStencil(stencilValue);

	public void Draw(IDrawable drawable) => _target.Draw(drawable);

	public void Draw(IDrawable drawable, RenderStates states) => _target.Draw(drawable, states);

	public void Draw(Vertex[] vertices, PrimitiveType type) => _target.Draw(vertices, type);

	public void Draw(Vertex[] vertices, PrimitiveType type, RenderStates states)
		=> _target.Draw(vertices, type, states);

	public void Draw(Vertex[] vertices, uint start, uint count, PrimitiveType type)
		=> _target.Draw(vertices, start, count, type);

	public void Draw(Vertex[] vertices, uint start, uint count, PrimitiveType type, RenderStates states)
		=> _target.Draw(vertices, start, count, type, states);

	public bool SetActive(bool active) => _target.SetActive(active);

	public void PushGLStates() => _target.PushGLStates();

	public void PopGLStates() => _target.PopGLStates();

	public void ResetGLStates() => _target.ResetGLStates();
}