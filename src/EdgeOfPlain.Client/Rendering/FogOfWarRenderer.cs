using System;
using System.Numerics;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Worlds;
using SFML.Graphics;
using SFML.System;

using SfColor = SFML.Graphics.Color;

namespace EdgeOfPlain.Client.Rendering;

public sealed class FogOfWarRenderer(IRenderTarget target) : IDisposable
{
	private const byte UnexploredR = 8;
	private const byte UnexploredG = 12;
	private const byte UnexploredB = 18;
	private const byte UnexploredA = 240;

	private const byte ExploredR = 10;
	private const byte ExploredG = 14;
	private const byte ExploredB = 22;
	private const byte ExploredA = 145;

	private readonly IRenderTarget _target = target ?? throw new ArgumentNullException(nameof(target));
	private readonly Vertex[] _quad = new Vertex[6];
	private View? _view;
	private Texture? _texture;
	private byte[] _rgbaBuffer = [];
	private int _width;
	private int _height;
	private int _uploadedVersion = -1;
	private int _uploadedViewerGroup = int.MinValue;

	public void Draw(Camera2D camera, GameWorld? world, FogOfWarService? fog, int viewerPlayerId)
	{
		if (world is null || fog is null || !fog.Enabled) return;
		if (fog.Width <= 0 || fog.Height <= 0) return;

		var viewerGroup = FogOfWarService.ResolveViewerGroup(world.Players, viewerPlayerId);
		EnsureTexture(fog, world, viewerPlayerId, viewerGroup);
		if (_texture is null) return;

		var bounds = world.Map.Bounds;
		var u = fog.Width;
		var v = fog.Height;

		var topLeft = new Vector2f(bounds.Left, bounds.Top);
		var topRight = new Vector2f(bounds.Right, bounds.Top);
		var bottomRight = new Vector2f(bounds.Right, bounds.Bottom);
		var bottomLeft = new Vector2f(bounds.Left, bounds.Bottom);

		_quad[0] = new Vertex(topLeft, SfColor.White, new Vector2f(0f, 0f));
		_quad[1] = new Vertex(topRight, SfColor.White, new Vector2f(u, 0f));
		_quad[2] = new Vertex(bottomRight, SfColor.White, new Vector2f(u, v));
		_quad[3] = new Vertex(topLeft, SfColor.White, new Vector2f(0f, 0f));
		_quad[4] = new Vertex(bottomRight, SfColor.White, new Vector2f(u, v));
		_quad[5] = new Vertex(bottomLeft, SfColor.White, new Vector2f(0f, v));

		ApplyCamera(camera);
		var states = RenderStates.Default;
		states.Texture = _texture;
		_target.Draw(_quad, 0, 6, PrimitiveType.Triangles, states);
	}

	public void Reset()
	{
		_texture?.Dispose();
		_texture = null;
		_view?.Dispose();
		_view = null;
		_width = 0;
		_height = 0;
		_uploadedVersion = -1;
		_uploadedViewerGroup = int.MinValue;
	}

	public void Dispose() => Reset();

	private void EnsureTexture(FogOfWarService fog, GameWorld world, int viewerPlayerId, int viewerGroup)
	{
		var sizeChanged = fog.Width != _width || fog.Height != _height || _texture is null;
		if (!sizeChanged && _uploadedVersion == fog.Version && _uploadedViewerGroup == viewerGroup)
			return;

		if (sizeChanged)
		{
			_texture?.Dispose();
			_width = fog.Width;
			_height = fog.Height;
			_texture = new Texture(new Vector2u((uint)_width, (uint)_height)) { Smooth = true };
			var required = _width * _height * 4;
			if (_rgbaBuffer.Length < required)
				_rgbaBuffer = new byte[required];
		}

		var grid = fog.GetVisibilityGrid(world.Players, viewerPlayerId);
		var tileCount = _width * _height;
		for (var i = 0; i < tileCount; i++)
		{
			var state = i < grid.Length ? (FogVisibility)grid[i] : FogVisibility.Unexplored;
			var offset = i * 4;
			switch (state)
			{
				case FogVisibility.Visible:
					_rgbaBuffer[offset] = 0;
					_rgbaBuffer[offset + 1] = 0;
					_rgbaBuffer[offset + 2] = 0;
					_rgbaBuffer[offset + 3] = 0;
					break;
				case FogVisibility.Explored:
					_rgbaBuffer[offset] = ExploredR;
					_rgbaBuffer[offset + 1] = ExploredG;
					_rgbaBuffer[offset + 2] = ExploredB;
					_rgbaBuffer[offset + 3] = ExploredA;
					break;
				default:
					_rgbaBuffer[offset] = UnexploredR;
					_rgbaBuffer[offset + 1] = UnexploredG;
					_rgbaBuffer[offset + 2] = UnexploredB;
					_rgbaBuffer[offset + 3] = UnexploredA;
					break;
			}
		}

		_texture!.Update(_rgbaBuffer, new Vector2u((uint)_width, (uint)_height), new Vector2u(0, 0));
		_uploadedVersion = fog.Version;
		_uploadedViewerGroup = viewerGroup;
	}

	private void ApplyCamera(Camera2D camera)
	{
		var pixels = new Vector2(_target.Size.X, _target.Size.Y);
		if (pixels.X <= 0f || pixels.Y <= 0f) return;

		var worldSize = camera.WorldSize(pixels);
		var current = _target.GetView();
		_view ??= new View();
		_view.Center = new Vector2f(camera.Position.X, camera.Position.Y);
		_view.Size = new Vector2f(worldSize.X, worldSize.Y);
		_view.Rotation = Angle.FromRadians(camera.Rotation);
		_view.Viewport = current.Viewport;
		_view.Scissor = current.Scissor;
		_target.SetView(_view);
	}
}
