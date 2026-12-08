using System;
using System.Numerics;
using EdgeOfPlain.Client.Rendering.RichText;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.UI.Widgets;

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

	private ISpriteBatch? _batch;
	private RichTextLayout? _layout;
	private string _layoutText = string.Empty;
	private int _layoutTextSize;
	private ColorF _layoutDefaultColor;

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

	private RichTextLayout GetLayout(ISpriteBatch batch)
	{
		if (_layout is not null
		    && ReferenceEquals(batch, _batch)
		    && string.Equals(_layoutText, Text, StringComparison.Ordinal)
		    && _layoutTextSize == TextSize
		    && _layoutDefaultColor == DefaultColor)
		{
			return _layout;
		}

		_layout = RichTextLayout.Build(batch, RichTextParser.Parse(Text, DefaultColor), TextSize);
		_batch = batch;
		_layoutText = Text;
		_layoutTextSize = TextSize;
		_layoutDefaultColor = DefaultColor;

		return _layout;
	}
}
