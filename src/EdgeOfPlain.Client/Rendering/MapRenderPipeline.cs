using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Maps;
using SFML.Graphics;
using SFML.Graphics.Glsl;
using SFML.System;
using Zio;

using SfColor = SFML.Graphics.Color;

namespace EdgeOfPlain.Client.Rendering;

public readonly record struct TileChunk(uint FirstVertex, uint VertexCount, RectangleF Bounds);

public sealed class TileMaterial(TextureData textureData, IRenderTarget target, ClientAssetCatalog assets) : IDisposable
{
	private readonly IRenderTarget _target = target ?? throw new ArgumentNullException(nameof(target));
	private readonly ClientAssetCatalog _assets = assets ?? throw new ArgumentNullException(nameof(assets));
	private readonly List<Vertex> _vertices = [];
	private readonly Dictionary<Vector2, TileChunk> _chunks = [];
	private VertexBuffer? _buffer;
	private Vector2 _chunkPosition;
	private RectangleF _chunkBounds;
	private uint _chunkStart;

	public TextureData TextureData { get; } = textureData ?? throw new ArgumentNullException(nameof(textureData));
	public Texture Texture => _assets.Get<Texture>(TextureData.TexturePath);
	public int VertexCount => _vertices.Count;
	public IReadOnlyDictionary<Vector2, TileChunk> Chunks => _chunks;

	public RectangleF MapUv(RectangleF local)
		=> new(
			TextureData.Uv.Left + local.Left * TextureData.Uv.Width,
			TextureData.Uv.Top + local.Top * TextureData.Uv.Height,
			local.Width * TextureData.Uv.Width,
			local.Height * TextureData.Uv.Height);

	public void BeginChunk(Vector2 position, RectangleF bounds)
	{
		_chunkPosition = position;
		_chunkBounds = bounds;
		_chunkStart = (uint)_vertices.Count;
	}

	public void EndChunk()
	{
		var count = (uint)_vertices.Count - _chunkStart;

		if (count > 0)
			_chunks.Add(_chunkPosition, new TileChunk(_chunkStart, count, _chunkBounds));
	}

	public void AddTile(int tileX, int tileY, MapTile tile)
		=> AddTileUv(tileX, tileY, tile.Uv);

	public void AddTileUv(int tileX, int tileY, RectangleF localUv)
	{
		var tileSize = GameMap.TileSize;
		var left = tileX * (float)tileSize;
		var top = tileY * (float)tileSize;
		var right = left + tileSize;
		var bottom = top + tileSize;
		var uv = MapUv(localUv);

		AddVertex(right, top, uv.Right, uv.Top);
		AddVertex(right, bottom, uv.Right, uv.Bottom);
		AddVertex(left, top, uv.Left, uv.Top);
		AddVertex(right, bottom, uv.Right, uv.Bottom);
		AddVertex(left, bottom, uv.Left, uv.Bottom);
		AddVertex(left, top, uv.Left, uv.Top);
	}

	public void Upload()
	{
		if (_vertices.Count == 0)
			return;

		_buffer?.Dispose();
		_buffer = new VertexBuffer(
			(uint)_vertices.Count,
			PrimitiveType.Triangles,
			VertexBuffer.UsageSpecifier.Dynamic);
		_buffer.Update([.. _vertices]);
	}

	public void Begin(Shader? shader, RectangleF? cameraBounds)
	{
		if (_buffer is null || _chunks.Count == 0) return;

		var states = RenderStates.Default;
		states.Shader = shader;
		states.Texture = Texture;

		foreach (var chunk in _chunks.Values)
		{
			if (cameraBounds is { } bounds && !Intersects(bounds, chunk.Bounds)) continue;

			_buffer.Draw(_target, chunk.FirstVertex, chunk.VertexCount, states);
		}
	}

	public void Dispose() => _buffer?.Dispose();

	private static bool Intersects(RectangleF left, RectangleF right)
		=> left.Left < right.Right &&
		   left.Right > right.Left &&
		   left.Top < right.Bottom &&
		   left.Bottom > right.Top;

	private void AddVertex(float x, float y, float u, float v)
		=> _vertices.Add(new Vertex(new Vector2f(x, y), SfColor.White, new Vector2f(u, v)));
}

public sealed class MapRenderPipeline : IRenderPipeline, IDisposable
{
	private sealed class OverlayPass(int priority, string rendererId, TileRenderer renderer)
	{
		public int Priority { get; } = priority;
		public string RendererId { get; } = rendererId;
		public TileRenderer Renderer { get; } = renderer;
	}

	private readonly IRenderTarget _target;
	private readonly ClientAssetCatalog _assets;
	private readonly View _view = new();
	private readonly List<TileRenderer> _renderers;
	private readonly Dictionary<string, TileRenderer> _renderersById;
	private readonly TileRenderer _defaultRenderer;
	private readonly List<OverlayPass> _overlayPasses = [];
	private readonly Dictionary<(int Priority, string RendererId), OverlayPass> _overlayPassesByKey = [];

	public MapRenderPipeline(GameMap map, ClientContext context)
		: this(map,
			(context ?? throw new ArgumentNullException(nameof(context))).RenderTarget,
			context.Assets)
	{
	}

	public MapRenderPipeline(GameMap map, IRenderTarget target, ClientAssetCatalog assets)
	{
		ArgumentNullException.ThrowIfNull(map);

		_target = target ?? throw new ArgumentNullException(nameof(target));
		_assets = assets ?? throw new ArgumentNullException(nameof(assets));
		_renderers = new List<TileRenderer>(map.Renderers.Count);
		_renderersById = new Dictionary<string, TileRenderer>(StringComparer.Ordinal);

		foreach (var definition in map.Renderers)
		{
			var renderer = new TileRenderer(definition, _target, _assets);
			_renderers.Add(renderer);
			_renderersById.Add(definition.Id, renderer);
		}

		_defaultRenderer = new TileRenderer(null, _target, _assets);
		Build(map);
	}

	public IReadOnlyList<TileRenderer> Renderers => _renderers;
	public int OverlayPassCount => _overlayPasses.Count;

	public void Begin(Camera2D? camera2D) => Begin(camera2D, 0f);

	public void Begin(Camera2D? camera2D, float elapsedSeconds)
	{
		ApplyCamera(camera2D);

		for (var i = 0; i < _renderers.Count; i++)
			_renderers[i].Begin(camera2D, elapsedSeconds);
		_defaultRenderer.Begin(camera2D, elapsedSeconds);

		for (var i = 0; i < _overlayPasses.Count; i++)
			_overlayPasses[i].Renderer.Begin(camera2D, elapsedSeconds);
	}

	public void End()
	{
		for (var i = 0; i < _renderers.Count; i++)
			_renderers[i].End();
		_defaultRenderer.End();

		for (var i = 0; i < _overlayPasses.Count; i++)
			_overlayPasses[i].Renderer.End();
	}

	private void Build(GameMap map)
	{
		var overlays = new List<MapTileOverlay>();
		var activeOverlays = new List<OverlayPass>();

		foreach (var mapChunk in map.Chunks)
		{
			foreach (var renderer in _renderers)
				renderer.BeginChunk(mapChunk.Position, mapChunk.Bounds);
			_defaultRenderer.BeginChunk(mapChunk.Position, mapChunk.Bounds);
			activeOverlays.Clear();
			for (var i = 0; i < _overlayPasses.Count; i++)
			{
				_overlayPasses[i].Renderer.BeginChunk(mapChunk.Position, mapChunk.Bounds);
				activeOverlays.Add(_overlayPasses[i]);
			}

			for (var localY = 0; localY < mapChunk.Rows; localY++)
			for (var localX = 0; localX < mapChunk.Columns; localX++)
			{
				var tileX = mapChunk.TileX + localX;
				var tileY = mapChunk.TileY + localY;
				var tile = map.GetTile(tileX, tileY);

				if (tile.IsEmpty) continue;

				var renderer = ResolveRenderer(tile);
				renderer.AddTile(tileX, tileY, tile);

				map.GetTileOverlays(tileX, tileY, overlays);
				for (var i = 0; i < overlays.Count; i++)
				{
					var overlay = overlays[i];
					var pass = GetOrCreateOverlayPass(overlay.Priority, overlay.Renderer, mapChunk, activeOverlays);
					pass.Renderer.AddOverlay(tileX, tileY, overlay.Tileset, overlay.Uv);
				}
			}

			foreach (var renderer in _renderers)
				renderer.EndChunk();
			_defaultRenderer.EndChunk();
			for (var i = 0; i < activeOverlays.Count; i++)
				activeOverlays[i].Renderer.EndChunk();
		}

		_overlayPasses.Sort(static (left, right) =>
		{
			var byPriority = left.Priority.CompareTo(right.Priority);
			return byPriority != 0 ? byPriority : string.CompareOrdinal(left.RendererId, right.RendererId);
		});

		foreach (var renderer in _renderers)
			renderer.Upload();
		_defaultRenderer.Upload();
		for (var i = 0; i < _overlayPasses.Count; i++)
			_overlayPasses[i].Renderer.Upload();
	}

	private OverlayPass GetOrCreateOverlayPass(
		int priority,
		TileRendererDef? definition,
		MapChunk currentChunk,
		List<OverlayPass> activeOverlays)
	{
		var rendererId = definition?.Id ?? string.Empty;
		var key = (priority, rendererId);
		if (_overlayPassesByKey.TryGetValue(key, out var existing))
			return existing;

		var renderer = new TileRenderer(definition, _target, _assets);
		renderer.BeginChunk(currentChunk.Position, currentChunk.Bounds);

		var pass = new OverlayPass(priority, rendererId, renderer);
		_overlayPassesByKey.Add(key, pass);
		_overlayPasses.Add(pass);
		activeOverlays.Add(pass);
		return pass;
	}

	private TileRenderer ResolveRenderer(MapTile tile)
	{
		if (tile.Renderer is { } definition && _renderersById.TryGetValue(definition.Id, out var renderer))
			return renderer;

		return _defaultRenderer;
	}

	private void ApplyCamera(Camera2D? source)
	{
		var pixels = new Vector2(_target.Size.X, _target.Size.Y);
		var camera = source ?? new Camera2D(pixels / 2f);
		var world = camera.WorldSize(pixels);
		var current = _target.GetView();
		var viewport = current.Viewport;
		var scissor = current.Scissor;

		_view.Center = new Vector2f(camera.Position.X, camera.Position.Y);
		_view.Size = new Vector2f(world.X, world.Y);
		_view.Rotation = Angle.FromRadians(camera.Rotation);
		_view.Viewport = viewport;
		_view.Scissor = scissor;
		_target.SetView(_view);
	}

	public void Dispose()
	{
		foreach (var renderer in _renderers)
			renderer.Dispose();
		_defaultRenderer.Dispose();
		for (var i = 0; i < _overlayPasses.Count; i++)
			_overlayPasses[i].Renderer.Dispose();
		_view.Dispose();
	}
}

public sealed class TileRenderer : IDisposable
{
	private readonly IRenderTarget _target;
	private readonly ClientAssetCatalog _assets;
	private readonly List<TileMaterial> _materials = [];
	private readonly Dictionary<UPath, TileMaterial> _materialsByTexture = [];
	private Vector2 _chunkPosition;
	private RectangleF _chunkBounds;
	private RectangleF? _cameraBounds;

	public TileRenderer(TileRendererDef? definition, IRenderTarget target, ClientAssetCatalog assets)
	{
		Definition = definition;
		_target = target ?? throw new ArgumentNullException(nameof(target));
		_assets = assets ?? throw new ArgumentNullException(nameof(assets));

		if (definition is null)
		{
			Shader = _assets.Get<Shader>(new UPath("/assets/base/Shaders/defaultTile.glsl"));
			return;
		}

		if (string.IsNullOrWhiteSpace(definition.ShaderPath)) return;
		Shader = _assets.Get<Shader>(definition.ShaderKey);
		ApplyUniforms(Shader, definition.Uniforms);
	}

	public TileRendererDef? Definition { get; }
	public Shader? Shader { get; }

	public IReadOnlyList<TileMaterial> Materials => _materials;

	public void BeginChunk(Vector2 position, RectangleF bounds)
	{
		_chunkPosition = position;
		_chunkBounds = bounds;

		foreach (var material in _materials)
			material.BeginChunk(position, bounds);
	}

	public void EndChunk()
	{
		foreach (var material in _materials)
			material.EndChunk();
	}

	public void AddTile(int tileX, int tileY, MapTile tile)
	{
		if (tile.Tileset is null)
			throw new InvalidOperationException($"Tile ({tileX},{tileY}) has no tileset material.");

		var material = GetOrCreateMaterial(tileX, tileY, tile.Tileset);
		material.AddTile(tileX, tileY, tile);
	}

	public void AddOverlay(int tileX, int tileY, MapTileset tileset, RectangleF uv)
	{
		ArgumentNullException.ThrowIfNull(tileset);
		var material = GetOrCreateMaterial(tileX, tileY, tileset);
		material.AddTileUv(tileX, tileY, uv);
	}

	private TileMaterial GetOrCreateMaterial(int tileX, int tileY, MapTileset tileset)
	{
		var textureKey = TextureData.NormalizeKey(tileset.TextureKey);

		if (!_materialsByTexture.TryGetValue(textureKey, out var material))
		{
			if (!_assets.TryGet<TextureData>(textureKey, out var texture))
				throw new InvalidOperationException(
					$"Tileset '{tileset.Definition.Id}' references missing texture '{textureKey}'.");

			material = new TileMaterial(texture, _target, _assets);
			material.BeginChunk(_chunkPosition, _chunkBounds);

			_materialsByTexture.Add(textureKey, material);
			_materials.Add(material);
		}

		return material;
	}

	public void Upload()
	{
		foreach (var material in _materials)
			material.Upload();
	}

	public void Begin(Camera2D? camera2D, float elapsedSeconds = 0f)
	{
		var pixels = new Vector2(_target.Size.X, _target.Size.Y);
		_cameraBounds = camera2D?.CullingBounds(pixels);

		if (Shader is { } shader && camera2D is { } camera)
		{
			var world = camera.WorldSize(pixels);
			shader.SetUniform("u_cameraPosition", new Vec2(camera.Position.X, camera.Position.Y));
			shader.SetUniform("u_cameraSize", new Vec2(world.X, world.Y));
			shader.SetUniform("u_cameraRotation", camera.Rotation);

			if (Definition is null || Definition.UseZoom || Definition.Id == "randomTileColor")
				shader.SetUniform("u_zoom", camera.Zoom);

			if (Definition is { UseTime: true })
				shader.SetUniform("u_time", elapsedSeconds);
		}

		foreach (var material in _materials)
			material.Begin(Shader, _cameraBounds);
	}

	public void End()
	{
	}

	public void Dispose()
	{
		foreach (var material in _materials)
			material.Dispose();
	}

	private void ApplyUniforms(Shader shader, IReadOnlyDictionary<string, ShaderUniform> uniforms)
	{
		foreach (var (name, uniform) in uniforms)
		{
			switch (uniform.Type)
			{
				case ShaderUniform.UniformType.Float:
					shader.SetUniform(name, Values(name, uniform, 1)[0]);
					break;

				case ShaderUniform.UniformType.Int:
					shader.SetUniform(name, (int)Values(name, uniform, 1)[0]);
					break;

				case ShaderUniform.UniformType.Bool:
					shader.SetUniform(name, Values(name, uniform, 1)[0] != 0f);
					break;

				case ShaderUniform.UniformType.Vec2:
					var vec2 = Values(name, uniform, 2);
					shader.SetUniform(name, new Vec2(vec2[0], vec2[1]));
					break;

				case ShaderUniform.UniformType.Vec3:
					var vec3 = Values(name, uniform, 3);
					shader.SetUniform(name, new Vec3(vec3[0], vec3[1], vec3[2]));
					break;

				case ShaderUniform.UniformType.Vec4:
					var vec4 = Values(name, uniform, 4);
					shader.SetUniform(name, new Vec4(vec4[0], vec4[1], vec4[2], vec4[3]));
					break;

				case ShaderUniform.UniformType.Mat3:
					var mat3 = Values(name, uniform, 9);
					shader.SetUniform(name, new Mat3(
						mat3[0], mat3[1], mat3[2],
						mat3[3], mat3[4], mat3[5],
						mat3[6], mat3[7], mat3[8]));
					break;

				case ShaderUniform.UniformType.Mat4:
					var mat4 = Values(name, uniform, 16);
					shader.SetUniform(name, new Mat4(
						mat4[0], mat4[1], mat4[2], mat4[3],
						mat4[4], mat4[5], mat4[6], mat4[7],
						mat4[8], mat4[9], mat4[10], mat4[11],
						mat4[12], mat4[13], mat4[14], mat4[15]));
					break;

				case ShaderUniform.UniformType.Sampler2D:
					if (string.IsNullOrWhiteSpace(uniform.Texture))
						throw new InvalidOperationException($"Shader uniform '{name}' requires a texture path.");

					shader.SetUniform(name,
						_assets.Get<Texture>(Definition!.ResolveResourcePath(uniform.Texture)));
					break;

				default:
					throw new InvalidOperationException($"Unsupported shader uniform type '{uniform.Type}'.");
			}
		}
	}

	private static float[] Values(string name, in ShaderUniform uniform, int expected)
	{
		var values = uniform.Value;

		if (values is null || values.Length != expected)
			throw new InvalidOperationException(
				$"Shader uniform '{name}' requires {expected} value(s), got {values?.Length ?? 0}.");

		return values;
	}
}