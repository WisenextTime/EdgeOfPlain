using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using SFML.Graphics;
using SFML.System;

namespace EdgeOfPlain.Client.Tests;

internal sealed class FakeUiSurface : IUiSurface
{
	private readonly FakeRenderTarget _target = new();

	public FakeUiSurface(Vector2u size)
	{
		_target.Size = size;
	}

	public Vector2u Size
	{
		get => _target.Size;
		set => _target.Size = value;
	}

	public bool IsSrgb => _target.IsSrgb;
	public View DefaultView => _target.DefaultView;
	public Vector2 SizeF => new(Size.X, Size.Y);
	public float Scale => 1f;
	public Vector2 Offset => Vector2.Zero;
	public int ComposeCalls { get; private set; }

	public bool Sync(Vector2u windowSize)
	{
		if (windowSize.X == 0 || windowSize.Y == 0 || windowSize == Size) return false;
		Size = windowSize;
		return true;
	}

	public Vector2 WindowToUi(Vector2 window) => window;
	public Vector2 UiToWindow(Vector2 ui) => ui;
	public void ClearTransparent() { }
	public void Compose(IRenderTarget window) => ComposeCalls++;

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
	public void Draw(Vertex[] vertices, PrimitiveType type, RenderStates states) => _target.Draw(vertices, type, states);
	public void Draw(Vertex[] vertices, uint start, uint count, PrimitiveType type) => _target.Draw(vertices, start, count, type);
	public void Draw(Vertex[] vertices, uint start, uint count, PrimitiveType type, RenderStates states) => _target.Draw(vertices, start, count, type, states);
	public bool SetActive(bool active) => _target.SetActive(active);
	public void PushGLStates() => _target.PushGLStates();
	public void PopGLStates() => _target.PopGLStates();
	public void ResetGLStates() => _target.ResetGLStates();
}
