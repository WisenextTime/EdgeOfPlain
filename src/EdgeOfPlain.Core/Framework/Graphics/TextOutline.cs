namespace EdgeOfPlain.Core.Framework.Graphics;

public readonly record struct TextOutline(float Thickness, ColorF Color)
{
	public static TextOutline None => default;

	public bool IsVisible => Thickness > 0f;

	public static TextOutline Black(float thickness = 1f) => new(thickness, ColorF.Black);
}
