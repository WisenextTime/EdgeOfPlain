using System;
using System.Numerics;
using EdgeOfPlain.Client.Api.Rendering;
using EdgeOfPlain.Client.Api.Rendering.RichText;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public sealed class RichTextLabel() : UiElement
{
	public RichTextLabel(string text) : this()
	{
		Text = text;
	}

	public string Text { get; set; } = string.Empty;

	public int TextSize { get; set; } = 24;

	public ColorF DefaultColor { get; set; } = ColorF.White;

	public TextOutline Outline { get; set; } = TextOutline.None;

	public bool AutoWrap { get; set; }

	public TextAlignment TextAlignment { get; set; } = TextAlignment.Left;

	public float? LineSpacing { get; set; }

	public IconCatalog? Icons { get; set; }

	private ISpriteBatch? _batch;
	private RichTextLayout? _layout;
	private string _layoutText = string.Empty;
	private int _layoutTextSize;
	private ColorF _layoutDefaultColor;
	private bool _layoutAutoWrap;
	private TextAlignment _layoutAlignment;
	private float _layoutWrapWidth;
	private float _layoutContainerWidth;
	private float? _layoutLineSpacing;

	public void SetAligned(
		ISpriteBatch batch,
		HorizontalAlignment horizontal,
		VerticalAlignment vertical,
		Vector2 margin = default)
	{
		ArgumentNullException.ThrowIfNull(batch);

		SetAligned(horizontal, vertical, size: null, margin: margin);
		ResolveAlignment(GetLayout(batch).Size);
	}

	protected override Vector2? GetContentSize(ISpriteBatch batch) => GetLayout(batch).Size;

	protected override void OnDraw(ISpriteBatch batch)
	{
		var layout = GetLayout(batch);
		var layer = (uint)(Layer + 1);

		foreach (var run in layout.Texts)
		{
			batch.DrawText(
				run.Content,
				TextSize,
				MathF.Round(Bounds.X + run.X),
				MathF.Round(Bounds.Y + run.Y),
				layer,
				run.Color,
				Outline);
		}

		foreach (var image in layout.Images)
		{
			var scale = Vector2.One * TextSize / 12;
			RenderMetadata draw;
			if (Icons is { } icons && icons.TryGetIcon(image.Id, out var icon))
				draw = PrepareDrawMetadata(layer, ColorF.White, texture: icon, scale: scale);
			else
				draw = PrepareDrawMetadata(layer, ColorF.Red, size: new Vector2(12f, 12f), scale: scale);

			batch.Draw(
				draw,
				MathF.Round(Bounds.X + image.Bounds.X),
				MathF.Round(Bounds.Y + image.Bounds.Y));
		}
	}

	private float AvailableWidth
	{
		get
		{
			if (Bounds.Width > 0f) return Bounds.Width;

			return AnchorMin.X == AnchorMax.X ? MathF.Max(0f, OffsetMax.X - OffsetMin.X) : 0f;
		}
	}

	private RichTextLayout GetLayout(ISpriteBatch batch)
	{
		var availableWidth = AvailableWidth;
		var wrapWidth = AutoWrap && availableWidth > 0f ? availableWidth : 0f;
		var containerWidth = availableWidth;

		if (_layout is not null
			&& ReferenceEquals(batch, _batch)
			&& string.Equals(_layoutText, Text, StringComparison.Ordinal)
			&& _layoutTextSize == TextSize
			&& _layoutDefaultColor == DefaultColor
			&& _layoutAutoWrap == AutoWrap
			&& _layoutAlignment == TextAlignment
			&& _layoutWrapWidth == wrapWidth
			&& _layoutContainerWidth == containerWidth
			&& _layoutLineSpacing == LineSpacing)
		{
			return _layout;
		}

		_layout = RichTextLayout.Build(
			batch,
			RichTextParser.Parse(Text, DefaultColor),
			TextSize,
			wrapWidth > 0f ? wrapWidth : null,
			TextAlignment,
			containerWidth > 0f ? containerWidth : null,
			LineSpacing);

		_batch = batch;
		_layoutText = Text;
		_layoutTextSize = TextSize;
		_layoutDefaultColor = DefaultColor;
		_layoutAutoWrap = AutoWrap;
		_layoutAlignment = TextAlignment;
		_layoutWrapWidth = wrapWidth;
		_layoutContainerWidth = containerWidth;
		_layoutLineSpacing = LineSpacing;

		return _layout;
	}
}
