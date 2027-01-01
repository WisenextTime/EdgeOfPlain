using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Tests;

internal sealed class RecordingSpriteBatch(ISpriteBatch measure) : ISpriteBatch
{
	public List<TextCall> Texts { get; } = [];

	public List<DrawCall> Draws { get; } = [];

	public List<RectangleF> Clips { get; } = [];

	public int ActiveClipDepth { get; private set; }

	public void Begin(Camera2D? camera2D = null) { }

	public void End() { }

	public void Draw(RenderMetadata metadata, float x, float y) => Draws.Add(new DrawCall(metadata with { }, x, y));

	public void PushClip(RectangleF rect)
	{
		Clips.Add(rect);
		ActiveClipDepth++;
	}

	public void PopClip() => ActiveClipDepth--;

	public void DrawText(string text, int size, float x, float y, uint layer)
		=> DrawText(text, size, x, y, layer, ColorF.White);

	public void DrawText(string text, int size, float x, float y, uint layer, ColorF color)
		=> DrawText(text, size, x, y, layer, color, TextOutline.None);

	public void DrawText(string text, int size, float x, float y, uint layer, ColorF color, TextOutline outline)
		=> Texts.Add(new TextCall(text, size, x, y, layer, color, outline));

	public Vector2 MeasureText(string text, int size) => measure.MeasureText(text, size);

	public Vector2 MeasureTextOffset(string text, int size) => measure.MeasureTextOffset(text, size);

	internal readonly record struct TextCall(
		string Content,
		int Size,
		float X,
		float Y,
		uint Layer,
		ColorF Color,
		TextOutline Outline);

	internal readonly record struct DrawCall(
		RenderMetadata Metadata,
		float X,
		float Y);
}
