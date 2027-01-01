using System;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Api.Rendering.RichText;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI;

public sealed class UiTooltip
{
	private ISpriteBatch? _cachedBatch;
	private RichTextLayout? _cachedLayout;
	private readonly RenderMetadata _drawMetadata = new();
	private string _cachedText = string.Empty;
	private int _cachedTextSize;
	private ColorF _cachedDefaultColor;
	private float _cachedWrapWidth;

	private float _elapsed;
	private bool _hasPointer;
	private bool _pointerDown;

	public UiTooltip(UiTheme? theme = null, IconCatalog? icons = null)
	{
		Icons = icons;
		if (theme is not null) ApplyTheme(theme);
	}

	public IconCatalog? Icons { get; set; }

	public float DelaySeconds
	{
		get;
		set
		{
			if (!float.IsFinite(value) || value < 0f)
				throw new ArgumentOutOfRangeException(nameof(value), value, "DelaySeconds must be finite and non-negative.");
			field = value;
		}
	} = 0.5f;

	public float MoveTolerance
	{
		get;
		set
		{
			if (!float.IsFinite(value) || value < 0f)
				throw new ArgumentOutOfRangeException(nameof(value), value, "MoveTolerance must be finite and non-negative.");
			field = value;
		}
	}

	public Vector2 CursorOffset { get; set; } = new(16f, 20f);

	public Vector2 Padding { get; set; } = new(12f, 8f);

	public float MaxWidth { get; set; } = 360f;

	public int TextSize { get; set; } = 24;

	public ColorF DefaultColor { get; set; } = ColorF.White;

	public TextOutline Outline { get; set; } = TextOutline.None;

	public int Layer { get; set; } = 10_000;

	public UPath BackgroundTexture { get; set; }

	public NineSlice? BackgroundNineSlice { get; set; }

	public ColorF BackgroundTint { get; set; } = ColorF.White;

	public ColorF FallbackFill { get; set; } = new(24, 28, 36, 235);

	public ColorF FallbackBorder { get; set; } = new(118, 128, 148, 255);

	public float FallbackBorderThickness { get; set; } = 1f;

	public bool IsVisible { get; private set; }

	public UiElement? Target { get; private set; }

	public string? ActiveText => IsVisible ? Target?.Tooltip : null;

	public Vector2 AnchorPosition { get; private set; }

	public RectangleF Bounds { get; private set; }

	public void ApplyTheme(UiTheme theme)
	{
		ArgumentNullException.ThrowIfNull(theme);

		if (theme.TryGetSprite(UiThemeKeys.Textures.Tooltip, UiThemeKeys.NineSlices.Tooltip, out var texture, out var slice))
		{
			BackgroundTexture = texture;
			BackgroundNineSlice = slice;
		}
		else
		{
			BackgroundTexture = UPath.Empty;
			BackgroundNineSlice = null;
		}
	}

	public void Reset()
	{
		Target = null;
		IsVisible = false;
		_elapsed = 0f;
		_hasPointer = false;
		_pointerDown = false;
		Bounds = RectangleF.Empty;
	}

	internal void UpdatePointer(UiRoot root, in PointerInput pointer)
	{
		_pointerDown = pointer.IsDown;

		var target = root.FindTooltipTarget(pointer.Position);
		var moved = !_hasPointer || HasMoved(pointer.Position, AnchorPosition, MoveTolerance);

		if (target is null)
		{
			Hide();
			_hasPointer = true;
			AnchorPosition = pointer.Position;
			return;
		}

		if (pointer.Pressed || !ReferenceEquals(target, Target) || moved)
		{
			Target = target;
			AnchorPosition = pointer.Position;
			_hasPointer = true;
			_elapsed = 0f;
			IsVisible = false;
			Bounds = RectangleF.Empty;
		}
	}

	internal void Advance(UiRoot root, float deltaSeconds)
	{
		if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0f) return;

		if (Target is null || !IsValidTarget(root, Target))
		{
			Hide();
			return;
		}

		if (_pointerDown || IsVisible) return;

		_elapsed += deltaSeconds;
		if (_elapsed >= DelaySeconds) IsVisible = true;
	}

	internal void Draw(UiRoot root, ISpriteBatch batch, Vector2 viewport)
	{
		if (!IsVisible) return;

		if (Target is null || !IsValidTarget(root, Target))
		{
			Hide();
			return;
		}

		var text = Target.Tooltip!;
		var wrapWidth = MaxWidth > 0f
			? viewport.X > 0f ? MathF.Max(1f, MathF.Min(MaxWidth, viewport.X - Padding.X * 2f)) : MaxWidth
			: 0f;

		var layout = GetLayout(batch, text, wrapWidth);
		var boxWidth = MathF.Ceiling(layout.Size.X + Padding.X * 2f);
		var boxHeight = MathF.Ceiling(layout.Size.Y + Padding.Y * 2f);

		var x = MathF.Round(AnchorPosition.X + CursorOffset.X);
		var y = MathF.Round(AnchorPosition.Y + CursorOffset.Y);

		if (viewport is { X: > 0f, Y: > 0f })
		{
			if (x + boxWidth > viewport.X)
			{
				var flippedX = MathF.Round(AnchorPosition.X - CursorOffset.X - boxWidth);
				x = flippedX >= 0f ? flippedX : MathF.Max(0f, viewport.X - boxWidth);
			}

			if (y + boxHeight > viewport.Y)
			{
				var flippedY = MathF.Round(AnchorPosition.Y - CursorOffset.Y - boxHeight);
				y = flippedY >= 0f ? flippedY : MathF.Max(0f, viewport.Y - boxHeight);
			}

			x = MathF.Max(0f, x);
			y = MathF.Max(0f, y);
		}

		Bounds = new RectangleF(x, y, boxWidth, boxHeight);

		var backgroundLayer = (uint)Math.Max(0, Layer);
		var contentLayer = backgroundLayer + 1;

		DrawBackground(batch, backgroundLayer, x, y, boxWidth, boxHeight);

		var contentX = x + Padding.X;
		var contentY = y + Padding.Y;

		foreach (var run in layout.Texts)
		{
			batch.DrawText(
				run.Content,
				TextSize,
				MathF.Round(contentX + run.X),
				MathF.Round(contentY + run.Y),
				contentLayer,
				run.Color,
				Outline);
		}

		foreach (var image in layout.Images)
		{
			var scale = Vector2.One * (TextSize / 12f);
			RenderMetadata draw;
			if (Icons is { } icons && icons.TryGetIcon(image.Id, out var icon))
				draw = PrepareDrawMetadata(contentLayer, ColorF.White, texture: icon, scale: scale);
			else
				draw = PrepareDrawMetadata(contentLayer, ColorF.Red, size: new Vector2(12f, 12f), scale: scale);

			batch.Draw(
				draw,
				MathF.Round(contentX + image.Bounds.X),
				MathF.Round(contentY + image.Bounds.Y));
		}
	}

	private void DrawBackground(ISpriteBatch batch, uint layer, float x, float y, float width, float height)
	{
		if (BackgroundTexture is { IsNull: false, IsEmpty: false })
		{
			if (BackgroundNineSlice is { } slice)
			{
				batch.DrawNineSlice(
					PrepareDrawMetadata(layer, BackgroundTint, texture: BackgroundTexture),
					slice,
					Bounds);
				return;
			}

			batch.Draw(
				PrepareDrawMetadata(layer, BackgroundTint, new Vector2(width, height), texture: BackgroundTexture),
				x,
				y);
			return;
		}

		batch.Draw(
			PrepareDrawMetadata(layer, FallbackFill, new Vector2(width, height)),
			x,
			y);

		if (FallbackBorderThickness <= 0f || FallbackBorder.A == 0) return;

		var thickness = FallbackBorderThickness;
		var border = PrepareDrawMetadata(layer, FallbackBorder);

		DrawBar(batch, border, x, y, width, thickness);
		DrawBar(batch, border, x, y + height - thickness, width, thickness);
		DrawBar(batch, border, x, y + thickness, thickness, height - thickness * 2f);
		DrawBar(batch, border, x + width - thickness, y + thickness, thickness, height - thickness * 2f);
	}

	private RenderMetadata PrepareDrawMetadata(
		uint layer,
		ColorF color,
		Vector2? size = null,
		UPath? texture = null,
		Vector2? scale = null)
	{
		_drawMetadata.Texture = texture;
		_drawMetadata.Shader = null;
		_drawMetadata.Layer = layer;
		_drawMetadata.Color = color;
		_drawMetadata.Source = null;
		_drawMetadata.Animation = null;
		_drawMetadata.AnimationTime = 0f;
		_drawMetadata.NineSlice = null;
		_drawMetadata.Size = size;
		_drawMetadata.Scale = scale ?? Vector2.One;
		_drawMetadata.Rotation = 0f;
		_drawMetadata.Origin = Vector2.Zero;
		return _drawMetadata;
	}

	private static void DrawBar(ISpriteBatch batch, RenderMetadata metadata, float x, float y, float width, float height)
	{
		if (width <= 0f || height <= 0f) return;

		metadata.Size = new Vector2(width, height);
		batch.Draw(metadata, x, y);
	}

	private RichTextLayout GetLayout(ISpriteBatch batch, string text, float wrapWidth)
	{
		if (_cachedLayout is not null
			&& ReferenceEquals(batch, _cachedBatch)
			&& string.Equals(_cachedText, text, StringComparison.Ordinal)
			&& _cachedTextSize == TextSize
			&& _cachedDefaultColor == DefaultColor
			&& _cachedWrapWidth == wrapWidth)
		{
			return _cachedLayout;
		}

		_cachedLayout = RichTextLayout.Build(
			batch,
			RichTextParser.Parse(text, DefaultColor),
			TextSize,
			wrapWidth > 0f ? wrapWidth : null);

		_cachedBatch = batch;
		_cachedText = text;
		_cachedTextSize = TextSize;
		_cachedDefaultColor = DefaultColor;
		_cachedWrapWidth = wrapWidth;

		return _cachedLayout;
	}

	private void Hide()
	{
		Target = null;
		IsVisible = false;
		_elapsed = 0f;
		Bounds = RectangleF.Empty;
	}

	private static bool HasMoved(Vector2 a, Vector2 b, float tolerance)
		=> tolerance <= 0f ? a != b : Vector2.DistanceSquared(a, b) > tolerance * tolerance;

	private static bool IsValidTarget(UiRoot root, UiElement target)
	{
		if (string.IsNullOrWhiteSpace(target.Tooltip)) return false;

		UiElement? current = target;
		while (current is not null)
		{
			if (!current.Visible) return false;
			if (ReferenceEquals(current, root)) return true;
			current = current.Parent;
		}

		return false;
	}
}
