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
		var quad = new RenderMetadata
		{
			Layer = (uint)Layer,
			Color = Color,
			Size = Size,
		};
		batch.Draw(quad, Bounds.X, Bounds.Y);
	}
}
