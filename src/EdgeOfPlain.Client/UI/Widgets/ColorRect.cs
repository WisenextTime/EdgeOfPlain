using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.UI.Widgets;

public class ColorRect() : UiElement
{
	public ColorF Color = ColorF.White;
	public bool BlockPointer = false;
	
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

	protected override bool OnPointer(in PointerInput pointer)
	{
		return BlockPointer;
	}
}
