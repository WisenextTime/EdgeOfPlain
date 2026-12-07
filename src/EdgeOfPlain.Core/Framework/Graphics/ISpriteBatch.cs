using System.Drawing;
using System.Numerics;

namespace EdgeOfPlain.Core.Framework.Graphics;

public interface ISpriteBatch : IRenderPipeline
{
	void Draw(RenderMetadata metadata, float x, float y);

	void PushClip(RectangleF rect);

	void PopClip();

	void DrawText(string text, int size, float x, float y, uint layer);

	void DrawText(string text, int size, float x, float y, uint layer, ColorF color);

	void DrawText(string text, int size, float x, float y, uint layer, ColorF color, TextOutline outline);

	Vector2 MeasureText(string text, int size);

	Vector2 MeasureTextOffset(string text, int size);
}