using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Logging;
using Microsoft.Extensions.Logging;
using SFML.Graphics;
using SFML.System;
using Zio;

using SfColor = SFML.Graphics.Color;

namespace EdgeOfPlain.Client.Rendering;

public sealed class SpriteBatch(IRenderTarget target, ClientAssetCatalog assets, UiFonts fonts)
	: ISpriteBatch, IDisposable
{
	private const float DefaultQuadSize = 16f;
	private const int MaxNineSliceParts = 256;

	private readonly IRenderTarget _target = target ?? throw new ArgumentNullException(nameof(target));
	private readonly ClientAssetCatalog _assets = assets ?? throw new ArgumentNullException(nameof(assets));
	private readonly UiFonts _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
	private readonly View _view = new();

	private readonly Dictionary<GroupKey, Bucket> _buckets = [];
	private readonly List<GroupKey> _activeKeys = [];
	private readonly List<TextEntry> _texts = [];
	private readonly Dictionary<uint, Text> _textCache = [];
	private readonly Dictionary<UPath, TextureData> _textureCache = new(UPathComparer.Ordinal);
	private readonly Stack<RectangleF> _clips = [];
	private readonly HashSet<(string SpriteId, UPath TexturePath)> _warnedAnimationFrames = [];

	public SpriteBatch(IRenderTarget target, ClientContext context)
		: this(target,
			(context ?? throw new ArgumentNullException(nameof(context))).Assets,
			context.Fonts)
	{
	}

	private Vector2 _pixels;
	private RectangleF? _cameraBounds;
	private bool _clipEmpty;

	private GroupKey _lastKey;
	private Bucket? _lastBucket;

	public int SubmittedSprites { get; private set; }

	public int CulledSprites { get; private set; }

	public int DrawnSprites { get; private set; }

	public int DrawCalls { get; private set; }

	public int BatchCount => _activeKeys.Count;

	public void Begin(Camera2D? camera = null) => StartFrame(camera);

	private void StartFrame(Camera2D? camera)
	{
		foreach (var key in _activeKeys) _buckets[key].Reset();

		_activeKeys.Clear();
		_lastBucket = null;
		_texts.Clear();
		_clips.Clear();
		_clipEmpty = false;

		var size = _target.Size;
		_pixels = new Vector2(size.X, size.Y);

		ResetScissor();
		_cameraBounds = camera?.CullingBounds(_pixels);
		ApplyCamera(camera);

		SubmittedSprites = 0;
		CulledSprites = 0;
		DrawnSprites = 0;
		DrawCalls = 0;
	}

	public void Draw(RenderMetadata metadata, float x, float y)
	{
		ArgumentNullException.ThrowIfNull(metadata);

		if (_clipEmpty) return;

		var texturePath = metadata.Texture is { IsEmpty: false } declaredTexture ? declaredTexture : (UPath?)null;
		var texture = texturePath is { } resolvedTexture ? ResolveTexture(resolvedTexture) : null;
		var shader = metadata.Shader is { IsEmpty: false } declaredShader ? declaredShader : (UPath?)null;
		var bucket = ResolveBucket(new GroupKey(metadata.Layer, texture?.TexturePath, shader));

		if (metadata.NineSlice is { } slice)
		{
			var offset = texture?.Source.Location ?? Point.Empty;

			AppendNineSlice(bucket, metadata, slice, x, y, offset.X, offset.Y);

			return;
		}

		SubmittedSprites++;

		if (!TryBuildQuad(metadata, texture, x, y, out var quad))
		{
			CulledSprites++;
			return;
		}

		bucket.Append(quad, metadata.Color);
	}

	public void PushClip(RectangleF rect)
	{
		Flush();

		var bounds = _clips.Count == 0
			? new RectangleF(0f, 0f, _pixels.X, _pixels.Y)
			: _clips.Peek();
		var clipped = Intersect(bounds, rect);

		_clips.Push(clipped);
		ApplyScissor(clipped);
	}

	public void PopClip()
	{
		Flush();

		if (_clips.Count == 0) return;

		_clips.Pop();

		ApplyScissor(_clips.Count == 0
			? new RectangleF(0f, 0f, _pixels.X, _pixels.Y)
			: _clips.Peek());
	}

	public void DrawText(string text, int size, float x, float y, uint layer)
		=> DrawText(text, size, x, y, layer, ColorF.White);

	public void DrawText(string text, int size, float x, float y, uint layer, ColorF color)
		=> DrawText(text, size, x, y, layer, color, TextOutline.None);

	public void DrawText(string text, int size, float x, float y, uint layer, ColorF color, TextOutline outline)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
		ArgumentOutOfRangeException.ThrowIfNegative(outline.Thickness, nameof(outline));

		if (string.IsNullOrEmpty(text)) return;

		if (_clipEmpty) return;

		_texts.Add(new TextEntry(text, (uint)size, x, y, layer, color, _texts.Count, outline));
	}

	public Vector2 MeasureText(string text, int size)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);

		if (string.IsNullOrEmpty(text)) return Vector2.Zero;

		var measure = ResolveText((uint)size);
		measure.DisplayedString = text;
		measure.OutlineThickness = 0f;

		var bounds = measure.GetLocalBounds();

		return new Vector2(bounds.Width, bounds.Height);
	}

	public Vector2 MeasureTextOffset(string text, int size)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);

		if (string.IsNullOrEmpty(text)) return Vector2.Zero;

		var measure = ResolveText((uint)size);
		measure.DisplayedString = text;
		measure.OutlineThickness = 0f;

		var bounds = measure.GetLocalBounds();

		return new Vector2(bounds.Left, bounds.Top);
	}

	public void End() => Flush();

	private void Flush()
	{
		if (_activeKeys.Count == 0 && _texts.Count == 0) return;

		if (_activeKeys.Count > 1)
			_activeKeys.Sort(static (left, right) => Compare(left, right));

		if (_texts.Count > 1) _texts.Sort(static (left, right) => CompareText(left, right));

		var textIndex = 0;

		for (var index = 0; index < _activeKeys.Count; index++)
		{
			var key = _activeKeys[index];

			while (textIndex < _texts.Count && _texts[textIndex].Layer < key.Layer)
				DrawTextItem(_texts[textIndex++]);

			DrawGroup(key);

			var lastOfLayer = index == _activeKeys.Count - 1 || _activeKeys[index + 1].Layer != key.Layer;

			if (!lastOfLayer) continue;

			while (textIndex < _texts.Count && _texts[textIndex].Layer == key.Layer)
				DrawTextItem(_texts[textIndex++]);
		}

		while (textIndex < _texts.Count) DrawTextItem(_texts[textIndex++]);

		foreach (var key in _activeKeys) _buckets[key].Reset();

		_activeKeys.Clear();
		_lastBucket = null;
		_texts.Clear();
	}

	public void Dispose()
	{
		foreach (var text in _textCache.Values) text.Dispose();

		_textCache.Clear();
		_textureCache.Clear();
		_texts.Clear();
		_buckets.Clear();
		_activeKeys.Clear();
		_clips.Clear();
		_view.Dispose();
	}

	private Bucket ResolveBucket(in GroupKey key)
	{
		if (_lastBucket is not null && key.Equals(_lastKey)) return _lastBucket;

		if (!_buckets.TryGetValue(key, out var bucket))
		{
			bucket = new Bucket();
			_buckets[key] = bucket;
		}

		if (bucket.Count == 0) _activeKeys.Add(key);

		_lastKey = key;
		_lastBucket = bucket;

		return bucket;
	}

	private void AppendNineSlice(Bucket bucket, RenderMetadata metadata, NineSlice slice, float x, float y,
		int sourceOffsetX, int sourceOffsetY)
	{
		var destination = new RectangleF(
			0f,
			0f,
			metadata.Size?.X ?? slice.Source.Width,
			metadata.Size?.Y ?? slice.Source.Height);

		var effective = slice;
		if (effective.Mode == NineSliceMode.Tile && effective.TiledPartCount(destination) > MaxNineSliceParts)
			effective = effective with { Mode = NineSliceMode.Stretch };

		var count = effective.CountParts(destination);
		if (count == 0) return;

		Span<NineSlicePart> parts = stackalloc NineSlicePart[count];
		var filled = effective.SplitParts(destination, parts);

		float cos = 1f, sin = 0f;
		if (metadata.Rotation != 0f)
		{
			cos = MathF.Cos(metadata.Rotation);
			sin = MathF.Sin(metadata.Rotation);
		}

		for (var index = 0; index < filled; index++)
		{
			var part = parts[index];

			var quad = BuildQuad(
				part.Destination.Left - metadata.Origin.X,
				part.Destination.Top - metadata.Origin.Y,
				part.Destination.Right - metadata.Origin.X,
				part.Destination.Bottom - metadata.Origin.Y,
				x, y, cos, sin,
				part.Source.Left + sourceOffsetX, part.Source.Top + sourceOffsetY,
				part.Source.Right + sourceOffsetX, part.Source.Bottom + sourceOffsetY);

			SubmittedSprites++;

			if (IsOutside(quad))
			{
				CulledSprites++;
				continue;
			}

			bucket.Append(quad, metadata.Color);
		}
	}

	private static Quad BuildQuad(
		float left, float top, float right, float bottom,
		float x, float y, float cos, float sin,
		float texLeft, float texTop, float texRight, float texBottom) =>
		new(
			x + left * cos - top * sin,
			y + left * sin + top * cos,
			x + right * cos - top * sin,
			y + right * sin + top * cos,
			x + right * cos - bottom * sin,
			y + right * sin + bottom * cos,
			x + left * cos - bottom * sin,
			y + left * sin + bottom * cos,
			texLeft, texTop, texRight, texBottom);

	private bool IsOutside(in Quad quad)
	{
		if (_cameraBounds is not { } bounds) return false;

		var minX = MathF.Min(MathF.Min(quad.X0, quad.X1), MathF.Min(quad.X2, quad.X3));
		var maxX = MathF.Max(MathF.Max(quad.X0, quad.X1), MathF.Max(quad.X2, quad.X3));
		var minY = MathF.Min(MathF.Min(quad.Y0, quad.Y1), MathF.Min(quad.Y2, quad.Y3));
		var maxY = MathF.Max(MathF.Max(quad.Y0, quad.Y1), MathF.Max(quad.Y2, quad.Y3));

		return maxX < bounds.Left || minX > bounds.Right || maxY < bounds.Top || minY > bounds.Bottom;
	}

	private bool TryBuildQuad(RenderMetadata metadata, TextureData? texture, float x, float y, out Quad quad)
	{
		var source = ResolveSource(metadata, texture, _warnedAnimationFrames);
		var natural = source is { } region
			? new Vector2(region.Width, region.Height)
			: metadata.Size ?? new Vector2(DefaultQuadSize);
		var scale = ResolveScale(metadata, natural);

		var width = natural.X;
		var height = natural.Y;

		float cos = 1f, sin = 0f;
		if (metadata.Rotation != 0f)
		{
			cos = MathF.Cos(metadata.Rotation);
			sin = MathF.Sin(metadata.Rotation);
		}

		var texLeft = source?.Left ?? 0;
		var texTop = source?.Top ?? 0;

		quad = BuildQuad(
			-metadata.Origin.X,
			-metadata.Origin.Y,
			width * scale.X - metadata.Origin.X,
			height * scale.Y - metadata.Origin.Y,
			x, y, cos, sin,
			texLeft, texTop, texLeft + width, texTop + height);

		return !IsOutside(quad);
	}

	internal static Rectangle? ResolveSource(
		RenderMetadata metadata,
		TextureData? texture,
		HashSet<(string SpriteId, UPath TexturePath)>? warnedFrames = null)
	{
		var local = metadata.Animation is { } animation
			? animation.GetFrame(metadata.AnimationTime)
			: metadata.Source;

		if (local is not { } source) return texture?.Source;

		if (metadata.Animation is not null && texture is { } atlas)
			source = ClampAnimationFrame(source, atlas, warnedFrames);

		if (texture is null) return source;

		return source with
		{
			X = source.X + texture.Source.X,
			Y = source.Y + texture.Source.Y
		};
	}

	private static Rectangle ClampAnimationFrame(
		Rectangle frame,
		TextureData texture,
		HashSet<(string SpriteId, UPath TexturePath)>? warnedFrames)
	{
		var bounds = new Rectangle(0, 0, texture.Source.Width, texture.Source.Height);
		var clamped = Rectangle.Intersect(frame, bounds);

		if (clamped == frame) return frame;

		if (warnedFrames is null || warnedFrames.Add((texture.SpriteId, texture.TexturePath)))
			LogUtils.Logger(typeof(SpriteBatch)).LogWarning(
				"Animation frame {Frame} exceeds the bounds of sprite '{SpriteId}' in '{TexturePath}'; clamping to {ClampedFrame}.",
				frame, texture.SpriteId, texture.TexturePath, clamped);

		return clamped;
	}

	private static RectangleF Intersect(RectangleF left, RectangleF right)
	{
		var x = MathF.Max(left.Left, right.Left);
		var y = MathF.Max(left.Top, right.Top);
		var width = MathF.Min(left.Right, right.Right) - x;
		var height = MathF.Min(left.Bottom, right.Bottom) - y;

		return new RectangleF(x, y, MathF.Max(0f, width), MathF.Max(0f, height));
	}

	private void ResetScissor()
	{
		_clipEmpty = false;

		var view = _target.GetView();
		view.Scissor = new FloatRect(new Vector2f(0f, 0f), new Vector2f(1f, 1f));
		_target.SetView(view);
	}

	private void ApplyScissor(RectangleF rect)
	{
		_clipEmpty = rect.Width <= 0f || rect.Height <= 0f || _pixels.X <= 0f || _pixels.Y <= 0f;

		var view = _target.GetView();
		view.Scissor = _clipEmpty
			? new FloatRect(new Vector2f(0f, 0f), new Vector2f(0f, 0f))
			: new FloatRect(
				new Vector2f(rect.Left / _pixels.X, rect.Top / _pixels.Y),
				new Vector2f(rect.Width / _pixels.X, rect.Height / _pixels.Y));

		_target.SetView(view);
	}

	private void ApplyCamera(Camera2D? source)
	{
		var camera = source ?? new Camera2D(new Vector2(_target.Size.X, _target.Size.Y) / 2);
		var world = camera.WorldSize(_pixels);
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

	private void DrawGroup(in GroupKey key)
	{
		var bucket = _buckets[key];
		if (bucket.Count == 0) return;

		var states = RenderStates.Default;
		states.Texture = key.Texture is { } texturePath ? _assets.Get<Texture>(texturePath) : null;
		states.Shader = key.Shader is { } shaderPath ? ResolveShader(shaderPath) : null;

		_target.Draw(bucket.Vertices, 0, (uint)bucket.Count, PrimitiveType.Triangles, states);

		DrawCalls++;
		DrawnSprites += bucket.Count / 6;
	}

	private void DrawTextItem(in TextEntry entry)
	{
		var text = ResolveText(entry.Size);

		text.DisplayedString = entry.Content;
		text.Position = new Vector2f(entry.X, entry.Y);
		text.FillColor = new SfColor(entry.Color.R, entry.Color.G, entry.Color.B, entry.Color.A);

		if (entry.Outline.IsVisible)
		{
			var outline = entry.Outline.Color;
			text.OutlineColor = new SfColor(outline.R, outline.G, outline.B, outline.A);
		}

		text.OutlineThickness = entry.Outline.IsVisible ? entry.Outline.Thickness : 0f;

		if (_cameraBounds is { } view)
		{
			var bounds = text.GetGlobalBounds();

			if (bounds.Left > view.Right || bounds.Left + bounds.Width < view.Left ||
			    bounds.Top > view.Bottom || bounds.Top + bounds.Height < view.Top)
				return;
		}

		_target.Draw(text, RenderStates.Default);
		DrawCalls++;
	}

	private Text ResolveText(uint size)
	{
		if (_textCache.TryGetValue(size, out var cached)) return cached;

		var text = new Text(_fonts.Pixel, string.Empty, size);
		_textCache[size] = text;

		return text;
	}

	internal TextureData ResolveTexture(UPath key)
	{
		if (_textureCache.TryGetValue(key, out var cached)) return cached;

		var resolved = _assets.Get<TextureData>(TextureData.NormalizeKey(key));
		_textureCache[key] = resolved;
		return resolved;
	}

	private Shader ResolveShader(UPath path) => _assets.Get<Shader>(path);

	private static Vector2 ResolveScale(RenderMetadata metadata, Vector2 natural)
	{
		if (metadata.Texture is null || metadata.Size is not { } size) return metadata.Scale;

		return new Vector2(
			natural.X > 0 ? size.X / natural.X * metadata.Scale.X : 0f,
			natural.Y > 0 ? size.Y / natural.Y * metadata.Scale.Y : 0f);
	}

	private static int Compare(in GroupKey left, in GroupKey right)
	{
		var result = left.Layer.CompareTo(right.Layer);
		if (result != 0) return result;

		result = string.CompareOrdinal(left.Texture?.FullName, right.Texture?.FullName);
		if (result != 0) return result;

		return string.CompareOrdinal(left.Shader?.FullName, right.Shader?.FullName);
	}

	private static int CompareText(in TextEntry left, in TextEntry right)
	{
		var result = left.Layer.CompareTo(right.Layer);

		return result != 0 ? result : left.Sequence.CompareTo(right.Sequence);
	}

	private sealed class Bucket
	{
		public Vertex[] Vertices = new Vertex[96];
		public int Count;

		public void Reset() => Count = 0;

		public void Append(in Quad quad, ColorF tint)
		{
			if (Count + 6 > Vertices.Length)
				Array.Resize(ref Vertices, Math.Max(Vertices.Length * 2, Count + 6));

			var color = new SfColor(tint.R, tint.G, tint.B, tint.A);

			var v0 = new Vertex(new Vector2f(quad.X0, quad.Y0), color, new Vector2f(quad.TexLeft, quad.TexTop));
			var v1 = new Vertex(new Vector2f(quad.X1, quad.Y1), color, new Vector2f(quad.TexRight, quad.TexTop));
			var v2 = new Vertex(new Vector2f(quad.X2, quad.Y2), color, new Vector2f(quad.TexRight, quad.TexBottom));
			var v3 = new Vertex(new Vector2f(quad.X3, quad.Y3), color, new Vector2f(quad.TexLeft, quad.TexBottom));

			Vertices[Count + 0] = v0;
			Vertices[Count + 1] = v1;
			Vertices[Count + 2] = v2;
			Vertices[Count + 3] = v0;
			Vertices[Count + 4] = v2;
			Vertices[Count + 5] = v3;

			Count += 6;
		}
	}

	private readonly record struct Quad(
		float X0,
		float Y0,
		float X1,
		float Y1,
		float X2,
		float Y2,
		float X3,
		float Y3,
		float TexLeft,
		float TexTop,
		float TexRight,
		float TexBottom);

	private readonly record struct TextEntry(
		string Content,
		uint Size,
		float X,
		float Y,
		uint Layer,
		ColorF Color,
		int Sequence,
		TextOutline Outline);

	private readonly record struct GroupKey(uint Layer, UPath? Texture, UPath? Shader);
}