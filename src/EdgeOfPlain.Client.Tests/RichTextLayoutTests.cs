using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Rendering.RichText;
using EdgeOfPlain.Client.Resource;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class RichTextLayoutTests : IDisposable
{
	private readonly UiFonts _fonts = new();
	private readonly FakeRenderTarget _contextTarget = new();
	private readonly FakeGameWindow _window = new();
	private readonly SpriteBatch _batch;

	public RichTextLayoutTests()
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

	private static IReadOnlyList<RichTextSpan> Parse(string text) => RichTextParser.Parse(text);

	[Fact]
	public void EmptyTextHasNoRunsAndNoSize()
	{
		var layout = RichTextLayout.Build(_batch, [], 24);

		Assert.Empty(layout.Texts);
		Assert.Empty(layout.Images);
		Assert.Equal(Vector2.Zero, layout.Size);
	}

	[Fact]
	public void ZeroWrapWidthDisablesWrapping()
	{
		var layout = RichTextLayout.Build(_batch, Parse("aaaa bbbb"), 24, wrapWidth: 0f);

		Assert.Equal("aaaa bbbb", Assert.Single(layout.Texts).Content);
	}

	[Fact]
	public void TrailingSpacesAreTrimmedWhenWrapping()
	{
		var wrapWidth = _batch.MeasureText("aaaa ", 24).X;
		var layout = RichTextLayout.Build(_batch, Parse("aaaa   bbbb"), 24, wrapWidth: wrapWidth);

		Assert.Equal(2, layout.Texts.Count);
		Assert.Equal("aaaa", layout.Texts[0].Content);
		Assert.Equal("bbbb", layout.Texts[1].Content);
	}

	[Fact]
	public void CjkCharactersBreakBetweenThemselves()
	{
		var characterWidth = _batch.MeasureText("中", 24).X;
		var layout = RichTextLayout.Build(_batch, Parse("中文中文"), 24, wrapWidth: characterWidth + 0.5f);

		Assert.Equal(4, layout.Texts.Count);
		Assert.All(layout.Texts, run => Assert.True(_batch.MeasureText(run.Content, 24).X <= characterWidth + 0.5f));
	}

	[Fact]
	public void EmptyLinesStillContributeHeight()
	{
		var lineHeight = _batch.MeasureText("A", 24).Y;
		var layout = RichTextLayout.Build(_batch, Parse("a\n\nb"), 24);

		Assert.Equal(2, layout.Texts.Count);
		Assert.True(
			layout.Texts[1].Y >= layout.Texts[0].Y + lineHeight,
			"The blank line between 'a' and 'b' must add one line height.");
	}

	[Fact]
	public void ImagesOccupyLineWidth()
	{
		var letterWidth = _batch.MeasureText("a", 24).X;
		var bWidth = _batch.MeasureText("b", 24).X;
		var layout = RichTextLayout.Build(_batch, Parse("a<icon>b"), 24, wrapWidth: letterWidth + 24f + bWidth + 0.5f);

		var image = Assert.Single(layout.Images);
		var b = Assert.Single(layout.Texts, run => run.Content == "b");

		Assert.Equal(letterWidth, image.Bounds.X, 2);
		Assert.Equal(letterWidth + 24f, b.X, 2);
		Assert.Equal(0f, image.Bounds.Y, 2);
		Assert.Equal(24f, image.Bounds.Width, 2);
		Assert.Equal(
			-MathF.Min(_batch.MeasureTextOffset("a", 24).Y, _batch.MeasureTextOffset("b", 24).Y),
			b.Y,
			2);
	}

	[Fact]
	public void WrappedImageStartsTheNextLine()
	{
		var layout = RichTextLayout.Build(_batch, Parse("a<icon>b"), 24, wrapWidth: 25f);

		var image = Assert.Single(layout.Images);
		var b = Assert.Single(layout.Texts, run => run.Content == "b");

		Assert.True(image.Bounds.Y > 0f);
		Assert.Equal(0f, b.X, 2);
	}

	[Fact]
	public void CenterAlignmentClampsWhenTheContainerIsNarrowerThanTheLine()
	{
		var layout = RichTextLayout.Build(
			_batch,
			Parse("abcd"),
			24,
			alignment: TextAlignment.Center,
			containerWidth: 1f);

		Assert.Equal(0f, Assert.Single(layout.Texts).X, 2);
	}

	[Fact]
	public void ContentSizeDoesNotGrowWithAlignmentContainer()
	{
		var width = _batch.MeasureText("abcd", 24).X;
		var layout = RichTextLayout.Build(
			_batch,
			Parse("abcd"),
			24,
			alignment: TextAlignment.Right,
			containerWidth: 320f);

		Assert.Equal(width, layout.Size.X, 2);
	}
}
