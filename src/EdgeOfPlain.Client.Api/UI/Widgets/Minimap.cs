using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Maps;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public readonly record struct MinimapInteraction(Vector2 NormalizedPosition, Vector2? WorldPosition, bool IsDrag);

public readonly record struct MinimapMarker(Vector2 WorldPosition, ColorF Color, float Size = 3f, UPath? Texture = null);

public sealed class Minimap : UiElement
{
	private readonly List<MinimapMarker> _markers = [];
	private float _mapAspectRatio = 1f;
	private float _cameraRectThickness = 1.5f;
	private bool _isDragging;

	public Minimap()
	{
		PointerBlockMode = PointerBlockMode.Consume;
	}

	public UPath? MapTexture { get; set; }

	public ColorF MapTint { get; set; } = ColorF.White;

	public ColorF LetterboxColor { get; set; } = ColorF.Black;

	public ColorF MapBackgroundColor { get; set; } = new(14, 20, 28, 255);

	public RectangleF WorldBounds { get; set; }

	public float MapAspectRatio
	{
		get => _mapAspectRatio;
		set => _mapAspectRatio = float.IsFinite(value) && value > 0f ? value : 1f;
	}

	public bool HasWorldBounds => WorldBounds is { Width: > 0f, Height: > 0f };

	public bool HasMapTexture => MapTexture is { IsNull: false, IsEmpty: false };

	public float EffectiveAspectRatio => HasWorldBounds ? WorldBounds.Width / WorldBounds.Height : _mapAspectRatio;

	public RectangleF? CameraWorldBounds { get; set; }

	public ColorF CameraRectColor { get; set; } = ColorF.White;

	public float CameraRectThickness
	{
		get => _cameraRectThickness;
		set => _cameraRectThickness = float.IsFinite(value) && value > 0f ? value : 0f;
	}

	public bool AllowLetterboxNavigation { get; set; }

	public float PaddingLeft { get; set; }

	public float PaddingTop { get; set; }

	public float PaddingRight { get; set; }

	public float PaddingBottom { get; set; }

	public RectangleF ContentBounds => ResolveContentBounds();

	public RectangleF MapBounds => ResolveMapBounds();

	public IReadOnlyList<MinimapMarker> Markers => _markers;

	public bool IsDragging => _isDragging;

	public event Action<Minimap, MinimapInteraction>? Navigated;

	public void SetPadding(float all) => SetPadding(all, all, all, all);

	public void SetPadding(float horizontal, float vertical) => SetPadding(horizontal, vertical, horizontal, vertical);

	public void SetPadding(float left, float top, float right, float bottom)
	{
		PaddingLeft = left;
		PaddingTop = top;
		PaddingRight = right;
		PaddingBottom = bottom;
	}

	public void SetMap(UPath? texture, float aspectRatio = 1f)
	{
		MapTexture = NormalizeTexture(texture);
		WorldBounds = RectangleF.Empty;
		MapAspectRatio = aspectRatio;
	}

	public void SetMap(UPath? texture, RectangleF worldBounds)
	{
		MapTexture = NormalizeTexture(texture);
		WorldBounds = worldBounds;
		if (worldBounds is { Width: > 0f, Height: > 0f })
			MapAspectRatio = worldBounds.Width / worldBounds.Height;
	}

	public void SetMap(GameMap map, UPath? texture = null)
	{
		ArgumentNullException.ThrowIfNull(map);
		SetMap(texture, map.Bounds);
	}

	public void ClearMap()
	{
		MapTexture = null;
		WorldBounds = RectangleF.Empty;
		_mapAspectRatio = 1f;
		CameraWorldBounds = null;
		_markers.Clear();
	}

	public void SetCameraViewport(Camera2D camera, Vector2 viewportPixels)
		=> CameraWorldBounds = viewportPixels is { X: > 0f, Y: > 0f }
			? camera.WorldBounds(viewportPixels)
			: null;

	public void ClearMarkers() => _markers.Clear();

	public void AddMarker(in MinimapMarker marker) => _markers.Add(marker);

	public void AddMarker(Vector2 worldPosition, ColorF color, float size = 3f, UPath? texture = null)
		=> _markers.Add(new MinimapMarker(worldPosition, color, size, NormalizeTexture(texture)));

	public bool TryScreenToNormalized(Vector2 screenPosition, out Vector2 normalized, bool clamp = false)
	{
		var mapRect = ResolveMapBounds();
		if (mapRect.Width <= 0f || mapRect.Height <= 0f)
		{
			normalized = Vector2.Zero;
			return false;
		}

		var u = (screenPosition.X - mapRect.X) / mapRect.Width;
		var v = (screenPosition.Y - mapRect.Y) / mapRect.Height;

		if (clamp)
		{
			normalized = new Vector2(Math.Clamp(u, 0f, 1f), Math.Clamp(v, 0f, 1f));
			return true;
		}

		if (u < 0f || u > 1f || v < 0f || v > 1f)
		{
			normalized = Vector2.Zero;
			return false;
		}

		normalized = new Vector2(u, v);
		return true;
	}

	public bool TryScreenToWorld(Vector2 screenPosition, out Vector2 worldPosition, bool clamp = false)
	{
		if (!HasWorldBounds || !TryScreenToNormalized(screenPosition, out var normalized, clamp))
		{
			worldPosition = Vector2.Zero;
			return false;
		}

		worldPosition = NormalizedToWorld(normalized);
		return true;
	}

	public Vector2 NormalizedToWorld(Vector2 normalized)
		=> HasWorldBounds
			? new Vector2(
				WorldBounds.X + normalized.X * WorldBounds.Width,
				WorldBounds.Y + normalized.Y * WorldBounds.Height)
			: Vector2.Zero;

	public Vector2 NormalizedToScreen(Vector2 normalized)
	{
		var mapRect = ResolveMapBounds();
		return new Vector2(
			mapRect.X + normalized.X * mapRect.Width,
			mapRect.Y + normalized.Y * mapRect.Height);
	}

	public Vector2 WorldToNormalized(Vector2 worldPosition)
		=> HasWorldBounds
			? new Vector2(
				(worldPosition.X - WorldBounds.X) / WorldBounds.Width,
				(worldPosition.Y - WorldBounds.Y) / WorldBounds.Height)
			: Vector2.Zero;

	public Vector2 WorldToScreen(Vector2 worldPosition)
		=> NormalizedToScreen(WorldToNormalized(worldPosition));

	protected override bool CapturesPointer => _isDragging;

	protected override bool OnPointer(in PointerInput pointer)
	{
		if (!Enabled)
		{
			_isDragging = false;
			return false;
		}

		if (_isDragging)
		{
			if (pointer.Released || !pointer.IsDown)
			{
				_isDragging = false;
				return true;
			}

			if (TryScreenToNormalized(pointer.Position, out var dragUv, clamp: true))
				EmitNavigated(dragUv, isDrag: true);

			return true;
		}

		if (pointer.Pressed && IsHovered)
		{
			if (TryScreenToNormalized(pointer.Position, out var uv, clamp: AllowLetterboxNavigation))
			{
				_isDragging = true;
				EmitNavigated(uv, isDrag: false);
			}

			return true;
		}

		return IsHovered;
	}

	protected override void OnDraw(ISpriteBatch batch)
	{
		var contentRect = ResolveContentBounds();
		if (contentRect.Width <= 0f || contentRect.Height <= 0f) return;

		var baseLayer = (uint)Layer;

		if (LetterboxColor.A > 0)
		{
			batch.Draw(
				PrepareDrawMetadata(baseLayer + 1, LetterboxColor, new Vector2(contentRect.Width, contentRect.Height)),
				contentRect.X,
				contentRect.Y);
		}

		var mapRect = ResolveMapBounds(contentRect);
		if (mapRect.Width <= 0f || mapRect.Height <= 0f) return;

		if (MapBackgroundColor.A > 0)
		{
			batch.Draw(
				PrepareDrawMetadata(baseLayer + 2, MapBackgroundColor, new Vector2(mapRect.Width, mapRect.Height)),
				mapRect.X,
				mapRect.Y);
		}

		if (HasMapTexture)
		{
			batch.Draw(
				PrepareDrawMetadata(baseLayer + 3, MapTint, new Vector2(mapRect.Width, mapRect.Height), texture: MapTexture!.Value),
				mapRect.X,
				mapRect.Y);
		}

		var drawMarkers = HasWorldBounds && _markers.Count > 0;
		var drawCamera = HasWorldBounds &&
		                 CameraWorldBounds is { Width: > 0f, Height: > 0f } &&
		                 CameraRectColor.A > 0 &&
		                 _cameraRectThickness > 0f;

		if (!drawMarkers && !drawCamera) return;

		batch.PushClip(mapRect);
		try
		{
			if (drawMarkers) DrawMarkers(batch, mapRect, baseLayer + 4);
			if (drawCamera) DrawCameraRect(batch, mapRect, CameraWorldBounds!.Value, baseLayer + 5);
		}
		finally
		{
			batch.PopClip();
		}
	}

	private void DrawMarkers(ISpriteBatch batch, RectangleF mapRect, uint layer)
	{
		for (var i = 0; i < _markers.Count; i++)
		{
			var marker = _markers[i];
			if (marker.Color.A == 0) continue;

			var size = MathF.Max(1f, marker.Size);
			var point = WorldToScreen(mapRect, marker.WorldPosition);
			var half = size / 2f;

			batch.Draw(
				PrepareDrawMetadata(
					layer,
					marker.Color,
					new Vector2(size, size),
					texture: marker.Texture is { IsNull: false, IsEmpty: false } tex ? (UPath?)tex : null),
				point.X - half,
				point.Y - half);
		}
	}

	private void DrawCameraRect(ISpriteBatch batch, RectangleF mapRect, RectangleF cameraWorld, uint layer)
	{
		var topLeft = WorldToScreen(mapRect, new Vector2(cameraWorld.Left, cameraWorld.Top));
		var bottomRight = WorldToScreen(mapRect, new Vector2(cameraWorld.Right, cameraWorld.Bottom));
		var left = MathF.Min(topLeft.X, bottomRight.X);
		var top = MathF.Min(topLeft.Y, bottomRight.Y);
		var width = MathF.Max(0f, MathF.Abs(bottomRight.X - topLeft.X));
		var height = MathF.Max(0f, MathF.Abs(bottomRight.Y - topLeft.Y));
		if (width <= 0f || height <= 0f) return;

		var thickness = _cameraRectThickness;
		var verticalSpan = MathF.Max(0f, height - thickness * 2f);

		// Top edge
		DrawSolidRect(batch, left, top, width, MathF.Min(thickness, height), layer, CameraRectColor);
		// Bottom edge
		if (height > thickness)
		{
			var bottomHeight = MathF.Min(thickness, height - thickness);
			DrawSolidRect(batch, left, top + height - bottomHeight, width, bottomHeight, layer, CameraRectColor);
		}
		// Left & right edges
		if (verticalSpan > 0f)
		{
			var leftWidth = MathF.Min(thickness, width);
			DrawSolidRect(batch, left, top + thickness, leftWidth, verticalSpan, layer, CameraRectColor);
			if (width > thickness)
			{
				var rightWidth = MathF.Min(thickness, width - thickness);
				DrawSolidRect(batch, left + width - rightWidth, top + thickness, rightWidth, verticalSpan, layer, CameraRectColor);
			}
		}
	}

	private void DrawSolidRect(ISpriteBatch batch, float x, float y, float width, float height, uint layer, ColorF color)
	{
		if (width <= 0f || height <= 0f) return;

		batch.Draw(
			PrepareDrawMetadata(layer, color, new Vector2(width, height)),
			x,
			y);
	}

	private void EmitNavigated(Vector2 normalized, bool isDrag)
	{
		Vector2? world = HasWorldBounds ? NormalizedToWorld(normalized) : null;
		Navigated?.Invoke(this, new MinimapInteraction(normalized, world, isDrag));
	}

	private Vector2 WorldToScreen(RectangleF mapRect, Vector2 worldPosition)
	{
		var u = (worldPosition.X - WorldBounds.X) / WorldBounds.Width;
		var v = (worldPosition.Y - WorldBounds.Y) / WorldBounds.Height;
		return new Vector2(mapRect.X + u * mapRect.Width, mapRect.Y + v * mapRect.Height);
	}

	private RectangleF ResolveContentBounds()
	{
		var width = MathF.Max(0f, Bounds.Width - PaddingLeft - PaddingRight);
		var height = MathF.Max(0f, Bounds.Height - PaddingTop - PaddingBottom);
		if (width <= 0f || height <= 0f) return RectangleF.Empty;

		return new RectangleF(Bounds.X + PaddingLeft, Bounds.Y + PaddingTop, width, height);
	}

	private RectangleF ResolveMapBounds() => ResolveMapBounds(ResolveContentBounds());

	private RectangleF ResolveMapBounds(RectangleF content)
	{
		if (content.Width <= 0f || content.Height <= 0f) return RectangleF.Empty;

		var aspect = EffectiveAspectRatio;
		var contentAspect = content.Width / content.Height;

		float width;
		float height;
		if (contentAspect > aspect)
		{
			height = content.Height;
			width = height * aspect;
		}
		else
		{
			width = content.Width;
			height = width / aspect;
		}

		var roundedWidth = content.Width >= 1f ? Math.Clamp(MathF.Round(width), 1f, content.Width) : width;
		var roundedHeight = content.Height >= 1f ? Math.Clamp(MathF.Round(height), 1f, content.Height) : height;

		return new RectangleF(
			MathF.Round(content.X + (content.Width - roundedWidth) / 2f),
			MathF.Round(content.Y + (content.Height - roundedHeight) / 2f),
			roundedWidth,
			roundedHeight);
	}

	private static UPath? NormalizeTexture(UPath? texture)
		=> texture is { IsNull: false, IsEmpty: false } value ? (UPath?)value : null;
}
