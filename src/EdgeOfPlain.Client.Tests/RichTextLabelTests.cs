using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Rendering.RichText;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.UI.Widgets;
using EdgeOfPlain.Core.Framework.Graphics;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class RichTextLabelTests : IDisposable
{
	private readonly UiFonts _fonts = new();
	private readonly FakeRenderTarget _contextTarget = new();
	private readonly FakeGameWindow _window = new();
	private readonly FakeRenderTarget _target = new();
	private readonly SpriteBatch _batch;
	private readonly RecordingSpriteBatch _recording;

	public RichTextLabelTests()
	{
		GameContext.Initialize(_window, _fonts, _contextTarget);
		_batch = new SpriteBatch(_target);
		_recording = new RecordingSpriteBatch(_batch);
	}

	public void Dispose()
	{
		_batch.Dispose();
		ClientAssetsManager.Dispose();
		_fonts.Dispose();
	}

	[Fact]
	public void DrawsOneTextCallPerRunWithItsOwnColor()
	{
		var label = new RichTextLabel("a[red]b[/red]c") { TextSize = 24 };
		SetLabelBounds(label);

		label.Draw(_recording);

		Assert.Equal(3, _recording.Texts.Count);
		Assert.Equal(("a", ColorF.White), (_recording.Texts[0].Content, _recording.Texts[0].Color));
		Assert.Equal(("b", ColorF.Red), (_recording.Texts[1].Content, _recording.Texts[1].Color));
		Assert.Equal(("c", ColorF.White), (_recording.Texts[2].Content, _recording.Texts[2].Color));
	}

	[Fact]
	public void DrawsRunsLeftToRightByMeasuredWidth()
	{
		var label = new RichTextLabel("a[red]b[/red]") { TextSize = 24 };
		SetLabelBounds(label);

		label.Draw(_recording);

		var offset = _batch.MeasureText("a", 24).X;

		Assert.Equal(MathF.Round(label.Bounds.X), _recording.Texts[0].X);
		Assert.Equal(MathF.Round(label.Bounds.X + offset), _recording.Texts[1].X);
	}

	[Fact]
	public void MultilineTextDrawsRunsOnSeparateLines()
	{
		var label = new RichTextLabel("a\nb") { TextSize = 24 };
		SetLabelBounds(label);

		label.Draw(_recording);

		Assert.Equal(2, _recording.Texts.Count);
		Assert.True(_recording.Texts[1].Y > _recording.Texts[0].Y);
	}

	[Fact]
	public void EmptyTextDrawsNothing()
	{
		var label = new RichTextLabel(string.Empty) { TextSize = 24 };
		SetLabelBounds(label);

		label.Draw(_recording);

		Assert.Empty(_recording.Texts);
	}

	[Fact]
	public void LayoutAdvancesRunsAndReservesImageSpace()
	{
		var layout = RichTextLayout.Build(_batch, RichTextParser.Parse("a[red]b[/red][img=icon]c"), 24);

		var a = _batch.MeasureText("a", 24).X;
		var b = _batch.MeasureText("b", 24).X;

		Assert.Equal(3, layout.Texts.Count);
		Assert.Equal("b", layout.Texts[1].Content);
		Assert.Equal(ColorF.Red, layout.Texts[1].Color);
		Assert.Equal(0f, layout.Texts[0].X, 2);
		Assert.Equal(a, layout.Texts[1].X, 2);
		Assert.Equal(a + b, layout.Images[0].Bounds.X, 2);
		Assert.Equal(24f, layout.Images[0].Bounds.Width, 2);
		Assert.Equal(24f, layout.Images[0].Bounds.Height, 2);
		Assert.Equal(a + b + 24f, layout.Texts[2].X, 2);
	}

	[Fact]
	public void LayoutSplitsLinesOnNewlines()
	{
		var layout = RichTextLayout.Build(_batch, RichTextParser.Parse("a\nb"), 24);

		var lineHeight = _batch.MeasureText("a", 24).Y;
		var offsetA = _batch.MeasureTextOffset("a", 24).Y;
		var offsetB = _batch.MeasureTextOffset("b", 24).Y;

		Assert.Equal(2, layout.Texts.Count);
		Assert.Equal(-offsetA, layout.Texts[0].Y, 2);
		Assert.Equal(lineHeight - offsetB, layout.Texts[1].Y, 2);
		Assert.Equal(0f, layout.Texts[1].X, 2);
	}

	[Fact]
	public void LayoutAlignsImagesWithTheTextInkTop()
	{
		var layout = RichTextLayout.Build(_batch, RichTextParser.Parse("[img=icon]a"), 24);

		Assert.Equal(0f, layout.Images[0].Bounds.Y, 2);
		Assert.Equal(-layout.Texts[0].Y, _batch.MeasureTextOffset("a", 24).Y, 2);
		Assert.True(layout.Size.Y >= layout.Images[0].Bounds.Bottom, "Icon must fit in the line box.");
	}

	[Fact]
	public void EmptyTextHasZeroLayoutSize()
	{
		var layout = RichTextLayout.Build(_batch, RichTextParser.Parse(string.Empty), 24);

		Assert.Empty(layout.Texts);
		Assert.Empty(layout.Images);
		Assert.Equal(Vector2.Zero, layout.Size);
	}

	private static void SetLabelBounds(RichTextLabel label)
	{
		label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(320f, 80f));
	}

	internal sealed class RecordingSpriteBatch(ISpriteBatch measure) : ISpriteBatch
	{

		public List<TextCall> Texts { get; } = [];

		public void Begin(Camera2D? camera2D = null)
		{
		}

		public void End()
		{
		}

		public void Draw(RenderMetadata metadata, float x, float y)
		{
		}

		public void PushClip(RectangleF rect)
		{
		}

		public void PopClip()
		{
		}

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
	}
}
