using System;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Widgets;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class LabelTests : IDisposable
{
	private readonly UiFonts _fonts = new();
	private readonly FakeRenderTarget _contextTarget = new();
	private readonly FakeGameWindow _window = new();
	private readonly SpriteBatch _batch;

	public LabelTests()
	{
		GameContext.Initialize(_window, _fonts, _contextTarget);
		_batch = new SpriteBatch(new FakeRenderTarget());
	}

	public void Dispose()
	{
		_batch.Dispose();
		ClientAssetsManager.Dispose();
		_fonts.Dispose();
	}

	[Fact]
	public void TopLeftAnchorPlacesLabelTextAtViewportOffset()
	{
		var root = new UiRoot();
		var label = new Label("Edge of Plain") { TextSize = 48 };

		root.Add(label);

		var textSize = _batch.MeasureText(label.Text, label.TextSize);
		label.SetAnchored(Vector2.Zero, new Vector2(24f, 16f), textSize);

		root.Resize(new Vector2(1280f, 720f));

		Assert.Equal(24f, label.Bounds.X);
		Assert.Equal(16f, label.Bounds.Y);
		Assert.Equal(MathF.Round(textSize.X), label.Bounds.Width);
		Assert.Equal(MathF.Round(textSize.Y), label.Bounds.Height);
	}

	[Fact]
	public void AlignedLabelMeasuresItsOwnTextSize()
	{
		var root = new UiRoot();
		var label = new Label("Edge of Plain") { TextSize = 48 };

		root.Add(label);
		label.SetAligned(_batch, HorizontalAlignment.Center, VerticalAlignment.Bottom, new Vector2(0f, 32f));

		root.Resize(new Vector2(1280f, 720f));

		var textSize = _batch.MeasureText(label.Text, label.TextSize);
		Assert.Equal(640f - textSize.X / 2f, label.Bounds.X, 3);
		Assert.Equal(688f - textSize.Y, label.Bounds.Y, 3);
		Assert.Equal(textSize.X, label.Bounds.Width, 3);
		Assert.Equal(textSize.Y, label.Bounds.Height, 3);
	}

	[Fact]
	public void AlignedLabelFollowsTextChangesWhenDrawn()
	{
		var root = new UiRoot();
		var label = new Label("A") { TextSize = 48 };

		root.Add(label);
		label.SetAligned(_batch, HorizontalAlignment.Center, VerticalAlignment.Center);
		root.Resize(new Vector2(1280f, 720f));

		var narrowWidth = label.Bounds.Width;

		label.Text = "多语言本地化 A longer sentence";
		label.Draw(_batch);

		var measured = _batch.MeasureText(label.Text, label.TextSize);

		Assert.True(label.Bounds.Width > narrowWidth);
		Assert.InRange(label.Bounds.Width, measured.X - 1f, measured.X + 1f);
		Assert.InRange(label.Bounds.X + label.Bounds.Width / 2f, 639f, 641f);
		Assert.InRange(label.Bounds.Y + label.Bounds.Height / 2f, 359f, 361f);
	}

	[Fact]
	public void LabelWrapsTextWhenAutoWrapIsEnabled()
	{
		var recording = new RecordingSpriteBatch(_batch);
		var label = new Label("aaaa bbbb") { TextSize = 24, AutoWrap = true };
		label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(_batch.MeasureText("aaaa ", 24).X, 80f));

		label.Draw(recording);

		Assert.Equal(2, recording.Texts.Count);
		Assert.Equal("aaaa", recording.Texts[0].Content);
		Assert.Equal("bbbb", recording.Texts[1].Content);
		Assert.True(recording.Texts[1].Y > recording.Texts[0].Y);
	}

	[Fact]
	public void LabelDoesNotWrapByDefault()
	{
		var recording = new RecordingSpriteBatch(_batch);
		var label = new Label("aaaa bbbb") { TextSize = 24 };
		label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(_batch.MeasureText("aaaa ", 24).X, 80f));

		label.Draw(recording);

		var call = Assert.Single(recording.Texts);
		Assert.Equal("aaaa bbbb", call.Content);
	}

	[Fact]
	public void AutoWrappedLabelMeasuresMultilineContentSize()
	{
		var root = new UiRoot();
		var label = new Label("aaaa bbbb") { TextSize = 24, AutoWrap = true };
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
	public void LabelAlignmentPlacesTextInsideBounds()
	{
		foreach (var alignment in new[] { TextAlignment.Left, TextAlignment.Center, TextAlignment.Right })
		{
			var recording = new RecordingSpriteBatch(_batch);
			var label = new Label("abcd") { TextSize = 24, TextAlignment = alignment };
			label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(320f, 80f));

			label.Draw(recording);

			var width = _batch.MeasureText("abcd", 24).X;
			var expected = alignment switch
			{
				TextAlignment.Left => 0f,
				TextAlignment.Center => (320f - width) / 2f,
				_ => 320f - width,
			};

			Assert.Equal(MathF.Round(expected), Assert.Single(recording.Texts).X);
		}
	}

	[Fact]
	public void LabelParsesEscapedNewlines()
	{
		var recording = new RecordingSpriteBatch(_batch);
		var label = new Label(@"a\nb") { TextSize = 24 };
		label.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(320f, 80f));

		label.Draw(recording);

		Assert.Equal(2, recording.Texts.Count);
		Assert.Equal("a", recording.Texts[0].Content);
		Assert.Equal("b", recording.Texts[1].Content);
		Assert.True(recording.Texts[1].Y > recording.Texts[0].Y);
	}

	[Fact]
	public void LabelAddsDefaultLineSpacingAndSupportsCustomOverride()
	{
		var line1Height = _batch.MeasureText("自定义", 24).Y;
		var line2Height = _batch.MeasureText("遭遇战", 24).Y;

		var root = new UiRoot();
		var label = new Label(@"自定义\n遭遇战") { TextSize = 24 };
		root.Add(label);
		label.SetAligned(_batch, HorizontalAlignment.Center, VerticalAlignment.Center);
		root.Resize(new Vector2(1280f, 720f));

		var expectedDefaultHeight = line1Height + EdgeOfPlain.Client.Rendering.RichText.RichTextLayout.DefaultLineSpacing(24) + line2Height;
		Assert.Equal(expectedDefaultHeight, label.Bounds.Height, 2);

		label.LineSpacing = 12f;
		var recording = new RecordingSpriteBatch(_batch);
		label.Draw(recording);

		var expectedDelta = line1Height + 12f
			+ _batch.MeasureTextOffset("自定义", 24).Y
			- _batch.MeasureTextOffset("遭遇战", 24).Y;
		Assert.InRange(recording.Texts[1].Y - recording.Texts[0].Y, expectedDelta - 1f, expectedDelta + 1f);
	}
}
