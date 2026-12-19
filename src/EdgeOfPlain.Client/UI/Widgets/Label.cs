using System;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Rendering.RichText;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.UI.Widgets;

public class Label() : UiElement, IUiXmlElement
{
	public Label(string text) : this()
	{
		Text = text;
	}

	public string Text { get; set; } = string.Empty;

	public int TextSize { get; set; } = 24;

	public ColorF TextColor { get; set; } = ColorF.Black;

	public TextOutline Outline { get; set; } = TextOutline.None;

	public bool AutoWrap { get; set; }

	public TextAlignment TextAlignment { get; set; } = TextAlignment.Center;

	public float? LineSpacing { get; set; }

	private ISpriteBatch? _measuredBatch;
	private RichTextLayout? _layout;
	private string _measuredText = string.Empty;
	private int _measuredTextSize;
	private ColorF _measuredColor;
	private bool _measuredAutoWrap;
	private TextAlignment _measuredAlignment;
	private float _measuredWrapWidth;
	private float _measuredContainerWidth;
	private float? _measuredLineSpacing;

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
				TextColor = UiXmlParsers.ParseColor(value, name);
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
		if (string.IsNullOrEmpty(Text)) return;

		var layout = GetLayout(batch);
		var top = MathF.Round(Bounds.Y + (Bounds.Height - layout.Size.Y) / 2f);
		var layer = (uint)(Layer + 1);

		foreach (var run in layout.Texts)
		{
			batch.DrawText(
				run.Content,
				TextSize,
				MathF.Round(Bounds.X + run.X),
				MathF.Round(top + run.Y),
				layer,
				TextColor,
				Outline);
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
			&& ReferenceEquals(batch, _measuredBatch)
			&& _measuredTextSize == TextSize
			&& string.Equals(_measuredText, Text, StringComparison.Ordinal)
			&& _measuredColor == TextColor
			&& _measuredAutoWrap == AutoWrap
			&& _measuredAlignment == TextAlignment
			&& _measuredWrapWidth == wrapWidth
			&& _measuredContainerWidth == containerWidth
			&& _measuredLineSpacing == LineSpacing)
		{
			return _layout;
		}

		_layout = RichTextLayout.Build(
			batch,
			[RichTextSpan.Text(Text, TextColor)],
			TextSize,
			wrapWidth > 0f ? wrapWidth : null,
			TextAlignment,
			containerWidth > 0f ? containerWidth : null,
			LineSpacing);

		_measuredBatch = batch;
		_measuredText = Text;
		_measuredTextSize = TextSize;
		_measuredColor = TextColor;
		_measuredAutoWrap = AutoWrap;
		_measuredAlignment = TextAlignment;
		_measuredWrapWidth = wrapWidth;
		_measuredContainerWidth = containerWidth;
		_measuredLineSpacing = LineSpacing;

		return _layout;
	}
}
