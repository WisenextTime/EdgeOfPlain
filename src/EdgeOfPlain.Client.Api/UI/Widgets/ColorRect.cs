using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public class ColorRect() : UiElement
{
	public ColorF Color { get; set; } = ColorF.White;
	
	public ColorRect(ColorF color) : this()
	{
		Color = color;
	}

	protected override void OnDraw(ISpriteBatch batch)
	{
		batch.Draw(PrepareDrawMetadata((uint)Layer, Color, Size), Bounds.X, Bounds.Y);
	}
}
