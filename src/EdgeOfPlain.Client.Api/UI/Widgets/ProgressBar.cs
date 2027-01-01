using System;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public enum ProgressFillDirection
{
	LeftToRight,
	RightToLeft,
	BottomToTop,
	TopToBottom,
}

public sealed class ProgressBar : UiElement
{
	public static readonly Vector2 DefaultSize = new(160f, 16f);

	private float _minValue;
	private float _maxValue = 1f;
	private float _value;
	private int _cachedPercent = -1;
	private string _cachedPercentText = string.Empty;
	private ISpriteBatch? _measuredBatch;
	private string? _measuredText;
	private int _measuredTextSize;
	private Vector2 _cachedTextSize;
	private Vector2 _cachedTextOffset;

	public ProgressBar()
	{
		SetSize(DefaultSize);
	}

	public ProgressBar(UiTheme theme) : this()
	{
		if (theme.TryGetSprite(UiThemeKeys.Textures.ProgressBackground, UiThemeKeys.NineSlices.Progress, out var bgTex, out var bgSlice))
		{
			TrackTexture = bgTex;
			TrackNineSlice = bgSlice;
		}

		if (theme.TryGetSprite(UiThemeKeys.Textures.ProgressFill, UiThemeKeys.NineSlices.ProgressFill, out var fillTex, out var fillSlice))
		{
			FillTexture = fillTex;
			FillNineSlice = fillSlice;
		}
	}

	public float MinValue
	{
		get => _minValue;
		set
		{
			if (!float.IsFinite(value))
				throw new ArgumentOutOfRangeException(nameof(value), value, "MinValue must be finite.");
			_minValue = value;
		}
	}

	public float MaxValue
	{
		get => _maxValue;
		set
		{
			if (!float.IsFinite(value))
				throw new ArgumentOutOfRangeException(nameof(value), value, "MaxValue must be finite.");
			_maxValue = value;
		}
	}

	public float Value
	{
		get => _value;
		set
		{
			if (!float.IsFinite(value))
				throw new ArgumentOutOfRangeException(nameof(value), value, "Value must be finite.");
			_value = value;
		}
	}

	public float ClampedValue => _maxValue > _minValue ? Math.Clamp(_value, _minValue, _maxValue) : _minValue;

	public float NormalizedValue
	{
		get
		{
			var span = _maxValue - _minValue;
			return !float.IsFinite(span) || span <= 0f ? 0f : Math.Clamp((_value - _minValue) / span, 0f, 1f);
		}
		set
		{
			if (!float.IsFinite(value))
				throw new ArgumentOutOfRangeException(nameof(value), value, "NormalizedValue must be finite.");
			var clamped = Math.Clamp(value, 0f, 1f);
			var span = _maxValue - _minValue;
			_value = float.IsFinite(span) && span > 0f ? _minValue + span * clamped : _minValue;
		}
	}

	public ProgressFillDirection FillDirection { get; set; } = ProgressFillDirection.LeftToRight;

	public bool ClipFill { get; set; }

	public float FillPaddingLeft { get; set; }

	public float FillPaddingTop { get; set; }

	public float FillPaddingRight { get; set; }

	public float FillPaddingBottom { get; set; }

	public UPath TrackTexture
	{
		get => BackgroundTexture;
		set => BackgroundTexture = value;
	}

	public NineSlice? TrackNineSlice
	{
		get => BackgroundNineSlice;
		set => BackgroundNineSlice = value;
	}

	public ColorF TrackTint
	{
		get => BackgroundTint;
		set => BackgroundTint = value;
	}

	public ColorF TrackColor { get; set; } = new(20, 26, 34, 230);

	public UPath FillTexture { get; set; }

	public NineSlice? FillNineSlice { get; set; }

	public ColorF FillTint { get; set; } = ColorF.White;

	public ColorF FillColor { get; set; } = new(78, 184, 112, 255);

	public string? Text { get; set; }

	public bool ShowPercentage { get; set; }

	public int TextSize { get; set; } = 14;

	public ColorF TextColor { get; set; } = ColorF.White;

	public TextOutline TextOutline { get; set; } = TextOutline.None;

	public RectangleF FillBounds => ResolveFillBounds(ResolveInnerBounds());

	public void SetRange(float min, float max)
	{
		if (!float.IsFinite(min))
			throw new ArgumentOutOfRangeException(nameof(min), min, "MinValue must be finite.");
		if (!float.IsFinite(max))
			throw new ArgumentOutOfRangeException(nameof(max), max, "MaxValue must be finite.");
		_minValue = min;
		_maxValue = max;
	}

	public void SetValue(float value)
	{
		if (!float.IsFinite(value))
			throw new ArgumentOutOfRangeException(nameof(value), value, "Value must be finite.");
		_value = _maxValue > _minValue ? Math.Clamp(value, _minValue, _maxValue) : value;
	}

	public void SetFillPadding(float all) => SetFillPadding(all, all, all, all);

	public void SetFillPadding(float horizontal, float vertical)
		=> SetFillPadding(horizontal, vertical, horizontal, vertical);

	public void SetFillPadding(float left, float top, float right, float bottom)
	{
		FillPaddingLeft = left;
		FillPaddingTop = top;
		FillPaddingRight = right;
		FillPaddingBottom = bottom;
	}

	protected override void DrawBackground(ISpriteBatch batch)
	{
		if (Bounds.Width <= 0f || Bounds.Height <= 0f) return;

		if (BackgroundTexture is { IsNull: false, IsEmpty: false })
		{
			base.DrawBackground(batch);
			return;
		}

		if (TrackColor.A == 0) return;

		batch.Draw(
			PrepareDrawMetadata((uint)Layer, TrackColor, Size),
			Bounds.X,
			Bounds.Y);
	}

	protected override void OnDraw(ISpriteBatch batch)
	{
		if (Bounds.Width <= 0f || Bounds.Height <= 0f) return;

		var innerRect = ResolveInnerBounds();
		var fillRect = ResolveFillBounds(innerRect);
		var fillLayer = (uint)Layer + 1;

		if (fillRect is { Width: > 0f, Height: > 0f })
		{
			if (ClipFill)
			{
				batch.PushClip(fillRect);
				try
				{
					DrawFill(batch, innerRect, fillLayer);
				}
				finally
				{
					batch.PopClip();
				}
			}
			else
			{
				DrawFill(batch, fillRect, fillLayer);
			}
		}

		var displayText = !string.IsNullOrEmpty(Text)
			? Text
			: ShowPercentage ? ResolvePercentageText() : null;

		if (!string.IsNullOrEmpty(displayText) && TextSize > 0)
		{
			var (textSize, textOffset) = MeasureDisplayText(batch, displayText, TextSize);
			var textX = MathF.Round(Bounds.X + (Bounds.Width - textSize.X) / 2f - textOffset.X);
			var textY = MathF.Round(Bounds.Y + (Bounds.Height - textSize.Y) / 2f - textOffset.Y);
			batch.DrawText(displayText, TextSize, textX, textY, (uint)Layer + 2, TextColor, TextOutline);
		}
	}

	private (Vector2 Size, Vector2 Offset) MeasureDisplayText(ISpriteBatch batch, string text, int size)
	{
		if (!ReferenceEquals(batch, _measuredBatch) ||
		    _measuredTextSize != size ||
		    !string.Equals(_measuredText, text, StringComparison.Ordinal))
		{
			_cachedTextSize = batch.MeasureText(text, size);
			_cachedTextOffset = batch.MeasureTextOffset(text, size);
			_measuredBatch = batch;
			_measuredText = text;
			_measuredTextSize = size;
		}

		return (_cachedTextSize, _cachedTextOffset);
	}

	private void DrawFill(ISpriteBatch batch, RectangleF destination, uint layer)
	{
		if (destination.Width <= 0f || destination.Height <= 0f) return;

		if (FillTexture is { IsNull: false, IsEmpty: false })
		{
			if (FillNineSlice is { } slice)
			{
				batch.DrawNineSlice(
					PrepareDrawMetadata(layer, FillTint, texture: FillTexture),
					slice,
					destination);
				return;
			}

			batch.Draw(
				PrepareDrawMetadata(layer, FillTint, new Vector2(destination.Width, destination.Height), texture: FillTexture),
				destination.X,
				destination.Y);
			return;
		}

		if (FillColor.A == 0) return;

		batch.Draw(
			PrepareDrawMetadata(layer, FillColor, new Vector2(destination.Width, destination.Height)),
			destination.X,
			destination.Y);
	}

	private RectangleF ResolveInnerBounds()
	{
		var width = MathF.Max(0f, Bounds.Width - FillPaddingLeft - FillPaddingRight);
		var height = MathF.Max(0f, Bounds.Height - FillPaddingTop - FillPaddingBottom);
		if (width <= 0f || height <= 0f) return RectangleF.Empty;

		return new RectangleF(Bounds.X + FillPaddingLeft, Bounds.Y + FillPaddingTop, width, height);
	}

	private RectangleF ResolveFillBounds(RectangleF inner)
	{
		if (inner.Width <= 0f || inner.Height <= 0f) return RectangleF.Empty;

		var progress = NormalizedValue;
		if (progress <= 0f) return RectangleF.Empty;

		return FillDirection switch
		{
			ProgressFillDirection.RightToLeft => new RectangleF(
				inner.Right - inner.Width * progress,
				inner.Y,
				inner.Width * progress,
				inner.Height),
			ProgressFillDirection.BottomToTop => new RectangleF(
				inner.X,
				inner.Bottom - inner.Height * progress,
				inner.Width,
				inner.Height * progress),
			ProgressFillDirection.TopToBottom => new RectangleF(
				inner.X,
				inner.Y,
				inner.Width,
				inner.Height * progress),
			_ => new RectangleF(
				inner.X,
				inner.Y,
				inner.Width * progress,
				inner.Height),
		};
	}

	private string ResolvePercentageText()
	{
		var percent = (int)MathF.Round(NormalizedValue * 100f);
		if (percent != _cachedPercent)
		{
			_cachedPercent = percent;
			_cachedPercentText = $"{percent}%";
		}

		return _cachedPercentText;
	}
}
