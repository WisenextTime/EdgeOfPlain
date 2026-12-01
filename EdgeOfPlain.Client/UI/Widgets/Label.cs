using System;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.UI.Widgets;

public class Label : UiElement
{
	public string Text { get; set; } = string.Empty;
	public int TextSize { get; set; } = 24;
	public ColorF TextColor { get; set; } = ColorF.Black;

	protected override void OnDraw(ISpriteBatch batch)
	{
		if (string.IsNullOrEmpty(Text)) return;
		var text = batch.MeasureText(Text, TextSize);
		var offset = batch.MeasureTextOffset(Text, TextSize);
		batch.DrawText(
			Text,
			TextSize,
			MathF.Round(Bounds.X + (Bounds.Width - text.X) / 2f - offset.X),
			MathF.Round(Bounds.Y + (Bounds.Height - text.Y) / 2f - offset.Y),
			(uint)(Layer + 1),
			TextColor);
	}
}