using System;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.UI.Widgets;

public class Label() : UiElement
{
	public Label(string text) : this()
	{
		Text = text;
	}
	public string Text { get; set; } = string.Empty;
	public int TextSize { get; set; } = 24;
	public ColorF TextColor { get; set; } = ColorF.Black;
	public TextOutline Outline { get; set; } = TextOutline.None;

	private ISpriteBatch? _measuredBatch;
	private string _measuredText = string.Empty;
	private int _measuredTextSize;
	private Vector2 _contentSize;
	private Vector2 _contentOffset;

	public void SetAligned(
		ISpriteBatch batch,
		HorizontalAlignment horizontal,
		VerticalAlignment vertical,
		Vector2 margin = default)
	{
		ArgumentNullException.ThrowIfNull(batch);

		SetAligned(horizontal, vertical, size: null, margin: margin);
		ResolveAlignment(MeasureContent(batch));
	}

	protected override Vector2? GetContentSize(ISpriteBatch batch) => MeasureContent(batch);

	protected override void OnDraw(ISpriteBatch batch)
	{
		if (string.IsNullOrEmpty(Text)) return;

		var text = MeasureContent(batch);
		var offset = _contentOffset;

		batch.DrawText(
			Text,
			TextSize,
			MathF.Round(Bounds.X + (Bounds.Width - text.X) / 2f - offset.X),
			MathF.Round(Bounds.Y + (Bounds.Height - text.Y) / 2f - offset.Y),
			(uint)(Layer + 1),
			TextColor,
			Outline);
	}

	private Vector2 MeasureContent(ISpriteBatch batch)
	{
		if (ReferenceEquals(batch, _measuredBatch)
			&& _measuredTextSize == TextSize
			&& string.Equals(_measuredText, Text, StringComparison.Ordinal))
		{
			return _contentSize;
		}

		_measuredBatch = batch;
		_measuredText = Text;
		_measuredTextSize = TextSize;
		_contentSize = batch.MeasureText(Text, TextSize);
		_contentOffset = batch.MeasureTextOffset(Text, TextSize);

		return _contentSize;
	}
}