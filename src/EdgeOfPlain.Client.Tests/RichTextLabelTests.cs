using System;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Rendering.RichText;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.UI;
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
		var label = new RichTextLabel("a[red]b[/]c") { TextSize = 24 };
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
		var label = new RichTextLabel("a[red]b[/]") { TextSize = 24 };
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
		var layout = RichTextLayout.Build(_batch, RichTextParser.Parse("a[red]b[/]<icon>c"), 24);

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
		var spacing = RichTextLayout.DefaultLineSpacing(24);

		Assert.Equal(2, layout.Texts.Count);
		Assert.Equal(-offsetA, layout.Texts[0].Y, 2);
		Assert.Equal(lineHeight + spacing - offsetB, layout.Texts[1].Y, 2);
		Assert.Equal(0f, layout.Texts[1].X, 2);
	}

	[Fact]
	public void LayoutAlignsImagesWithTheTextInkTop()
	{
		var layout = RichTextLayout.Build(_batch, RichTextParser.Parse("<icon>a"), 24);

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

	[Fact]
	public void RichTextLabelWrapsRunsWhenAutoWrapIsEnabled()
	{
		var label = new RichTextLabel("aa[red]bb[/]") { TextSize = 24, AutoWrap = true };
		label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(_batch.MeasureText("aa", 24).X, 80f));

		label.Draw(_recording);

		Assert.Equal(2, _recording.Texts.Count);
		Assert.Equal("aa", _recording.Texts[0].Content);
		Assert.Equal("bb", _recording.Texts[1].Content);
		Assert.Equal(ColorF.Red, _recording.Texts[1].Color);
		Assert.True(_recording.Texts[1].Y > _recording.Texts[0].Y);
	}

	[Fact]
	public void RichTextLabelDoesNotWrapWhenAutoWrapIsDisabled()
	{
		var label = new RichTextLabel("aa[red]bb[/]") { TextSize = 24 };
		label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(_batch.MeasureText("aa", 24).X, 80f));

		label.Draw(_recording);

		Assert.Equal(2, _recording.Texts.Count);
		Assert.Equal(_recording.Texts[0].Y, _recording.Texts[1].Y);
	}

	[Fact]
	public void RichTextLabelAlignmentPlacesRunsInsideBounds()
	{
		var label = new RichTextLabel("abcd") { TextSize = 24, TextAlignment = TextAlignment.Right };
		label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(320f, 80f));

		label.Draw(_recording);

		var width = _batch.MeasureText("abcd", 24).X;

		Assert.Equal(MathF.Round(320f - width), _recording.Texts[0].X);
	}

	[Fact]
	public void LayoutWrapsAtTheConfiguredWidth()
	{
		var width = _batch.MeasureText("aaaa ", 24).X;
		var layout = RichTextLayout.Build(_batch, RichTextParser.Parse("aaaa bbbb"), 24, wrapWidth: width);

		Assert.Equal(2, layout.Texts.Count);
		Assert.Equal("aaaa", layout.Texts[0].Content);
		Assert.Equal("bbbb", layout.Texts[1].Content);
		Assert.Equal(0f, layout.Texts[0].X, 2);
		Assert.Equal(0f, layout.Texts[1].X, 2);
		Assert.True(layout.Texts[1].Y > layout.Texts[0].Y);
	}

	[Fact]
	public void LayoutBreaksOverlongWords()
	{
		var width = _batch.MeasureText("aaaaa", 24).X;
		var layout = RichTextLayout.Build(_batch, RichTextParser.Parse("aaaaaaaa"), 24, wrapWidth: width);

		Assert.True(layout.Texts.Count >= 2, "A word wider than the line must be split.");

		foreach (var run in layout.Texts)
		{
			var runWidth = _batch.MeasureText(run.Content, 24).X;

			Assert.True(run.X < width + 0.5f, "Wrapped runs must start inside the line width.");
			Assert.True(
				runWidth <= width + 0.5f,
				$"Run '{run.Content}' is {runWidth} wide but the line width is {width}.");
		}
	}

	[Fact]
	public void LayoutAlignmentUsesContainerWidth()
	{
		var layout = RichTextLayout.Build(
			_batch,
			RichTextParser.Parse("ab\nabcd"),
			24,
			alignment: TextAlignment.Center,
			containerWidth: 320f);

		var ab = _batch.MeasureText("ab", 24).X;
		var abcd = _batch.MeasureText("abcd", 24).X;

		Assert.Equal((320f - ab) / 2f, layout.Texts[0].X, 2);
		Assert.Equal((320f - abcd) / 2f, layout.Texts[1].X, 2);
	}

	[Fact]
	public void LayoutRightAlignmentUsesContainerWidth()
	{
		var layout = RichTextLayout.Build(
			_batch,
			RichTextParser.Parse("ab\nabcd"),
			24,
			alignment: TextAlignment.Right,
			containerWidth: 320f);

		var ab = _batch.MeasureText("ab", 24).X;
		var abcd = _batch.MeasureText("abcd", 24).X;

		Assert.Equal(320f - ab, layout.Texts[0].X, 2);
		Assert.Equal(320f - abcd, layout.Texts[1].X, 2);
	}

	[Fact]
	public void DrawsMissingIconsAsRedPlaceholdersAtTheirSlot()
	{
		var label = new RichTextLabel("a<missing>") { TextSize = 24 };
		SetLabelBounds(label);

		label.Draw(_recording);

		var call = Assert.Single(_recording.Draws);
		var offset = _batch.MeasureText("a", 24).X;

		Assert.Equal(MathF.Round(label.Bounds.X + offset), call.X);
		Assert.Equal(MathF.Round(label.Bounds.Y), call.Y);
		Assert.Equal((uint)(label.Layer + 1), call.Metadata.Layer);
		Assert.Equal(new Vector2(12f, 12f), call.Metadata.Size);
		Assert.Equal(ColorF.Red, call.Metadata.Color);
		Assert.True(call.Metadata.Texture is null || call.Metadata.Texture.Value.IsEmpty);
	}

	[Fact]
	public void AutoWrappedRichTextLabelMeasuresMultilineContent()
	{
		var root = new UiRoot();
		var label = new RichTextLabel("aaaa bbbb") { TextSize = 24, AutoWrap = true };
		var wrapWidth = _batch.MeasureText("aaaa ", 24).X;

		root.Add(label);
		label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(wrapWidth, 200f));
		root.Resize(new Vector2(1280f, 720f));

		label.SetAligned(_batch, HorizontalAlignment.Left, VerticalAlignment.Top);

		Assert.True(
			label.Bounds.Height > _batch.MeasureText("A", 24).Y * 1.5f,
			"The wrapped content must measure more than one line high.");
	}

	[Fact]
	public void RichTextLabelParsesEscapedNewlines()
	{
		var label = new RichTextLabel(@"a\n[red]b[/]") { TextSize = 24 };
		SetLabelBounds(label);

		label.Draw(_recording);

		Assert.Equal(2, _recording.Texts.Count);
		Assert.Equal(("a", ColorF.White), (_recording.Texts[0].Content, _recording.Texts[0].Color));
		Assert.Equal(("b", ColorF.Red), (_recording.Texts[1].Content, _recording.Texts[1].Color));
		Assert.True(_recording.Texts[1].Y > _recording.Texts[0].Y);
	}

	[Fact]
	public void RichTextLabelUsesCustomLineSpacing()
	{
		var tight = new RichTextLabel("自定义\n遭遇战") { TextSize = 24, LineSpacing = 0f };
		var spaced = new RichTextLabel("自定义\n遭遇战") { TextSize = 24, LineSpacing = 12f };
		SetLabelBounds(tight);
		SetLabelBounds(spaced);

		var tightRecording = new RecordingSpriteBatch(_batch);
		var spacedRecording = new RecordingSpriteBatch(_batch);
		tight.Draw(tightRecording);
		spaced.Draw(spacedRecording);

		Assert.Equal(
			tightRecording.Texts[1].Y + 12f,
			spacedRecording.Texts[1].Y,
			1);
	}

	private static void SetLabelBounds(RichTextLabel label)
	{
		label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(320f, 80f));
	}
}
