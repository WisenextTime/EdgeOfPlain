using System;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Rendering.RichText;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.UI.Widgets;

public sealed class RichTextLabel() : UiElement, IUiXmlElement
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

	bool IUiXmlElement.TrySetXmlAttribute(string name, string value, in UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "fontsize":
				TextSize = UiXmlParsers.ParseInt(value, name);
				return true;
			case "color":
				DefaultColor = UiXmlParsers.ParseColor(value, name);
				return true;
			case "textalign":
				TextAlignment = UiXmlParsers.ParseEnum<TextAlignment>(value, name);
				return true;
			case "linespacing":
				LineSpacing = UiXmlParsers.ParseFloat(value, name);
				return true;
			default:
				return false;
		}
	}

	bool IUiXmlElement.TrySetXmlInnerText(string text, in UiXmlContext context)
	{
		Text = UiXmlParsers.ResolveText(text);
		return true;
	}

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
			var draw = new RenderMetadata
			{
				Layer = layer,
				Scale = Vector2.One * TextSize / 12,
			};
			if (IconManager.TryGetIcon(image.Id, out var icon))
				draw.Texture = icon;
			else
			{
				draw.Color = ColorF.Red;
				draw.Size = new Vector2(12f, 12f);
			}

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
