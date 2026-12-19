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

	[Fact]
	public void TrailingSpacesAreTrimmedWithoutWrapping()
	{
		var trimmed = RichTextLayout.Build(_batch, Parse("hello"), 24);
		var padded = RichTextLayout.Build(_batch, Parse("hello   "), 24);

		Assert.Equal("hello", Assert.Single(padded.Texts).Content);
		Assert.Equal(trimmed.Size.X, padded.Size.X, 2);
	}

	[Fact]
	public void TrailingSpacesMeasureTheSameWithAndWithoutWrapping()
	{
		var noWrap = RichTextLayout.Build(_batch, Parse("hello   "), 24);
		var wrapped = RichTextLayout.Build(_batch, Parse("hello   "), 24, wrapWidth: 1000f);

		Assert.Equal(noWrap.Size.X, wrapped.Size.X, 2);
		Assert.Equal(Assert.Single(noWrap.Texts).Content, Assert.Single(wrapped.Texts).Content);
	}

	[Fact]
	public void OverlongWordWithoutSpacesIsSplitToFit()
	{
		const string word = "abcdefghijklmnopqrstuvwxyz";
		var limit = _batch.MeasureText("ab", 24).X + 0.01f;
		var layout = RichTextLayout.Build(_batch, Parse(word), 24, wrapWidth: limit);

		Assert.True(layout.Texts.Count > 1, "A word wider than the line must be split.");
		Assert.Equal(word, string.Concat(layout.Texts.Select(run => run.Content)));
		Assert.True(layout.Size.X <= limit + 0.5f);
	}

	[Fact]
	public void OverlongUrlIsSplitToFit()
	{
		const string url = "https://example.com/very/long/path/to/resource?query=1";
		var limit = _batch.MeasureText("abcdefgh", 24).X + 0.01f;
		var layout = RichTextLayout.Build(_batch, Parse(url), 24, wrapWidth: limit);

		Assert.True(layout.Texts.Count > 1, "A URL wider than the line must be split.");
		Assert.Equal(url, string.Concat(layout.Texts.Select(run => run.Content)));
		Assert.True(layout.Size.X <= limit + 0.5f);
	}

	[Fact]
	public void SpaceRunsDoNotExceedTheWrapWidth()
	{
		var wrapWidth = _batch.MeasureText("a b", 24).X - 0.5f;
		var layout = RichTextLayout.Build(_batch, Parse("a" + new string(' ', 40) + "b"), 24, wrapWidth: wrapWidth);

		Assert.Equal(2, layout.Texts.Count);
		Assert.Equal("a", layout.Texts[0].Content);
		Assert.Equal("b", layout.Texts[1].Content);
		Assert.True(layout.Size.X <= wrapWidth + 0.5f);
	}

	[Fact]
	public void TrailingSpaceRunDoesNotAddANewLine()
	{
		var wrapWidth = _batch.MeasureText("abcd", 24).X;
		var reference = RichTextLayout.Build(_batch, Parse("abcd"), 24, wrapWidth: wrapWidth);
		var layout = RichTextLayout.Build(_batch, Parse("abcd" + new string(' ', 40)), 24, wrapWidth: wrapWidth);

		Assert.Equal(reference.Texts, layout.Texts);
		Assert.Equal(reference.Size, layout.Size);
	}

	[Fact]
	public void TrailingSpacesBeforeNewlineDoNotAddBlankLines()
	{
		var wrapWidth = _batch.MeasureText("abcd", 24).X;
		var layout = RichTextLayout.Build(
			_batch,
			Parse("abcd" + new string(' ', 40) + "\nb"),
			24,
			wrapWidth: wrapWidth);

		Assert.Equal(2, layout.Texts.Count);
		Assert.Equal("abcd", layout.Texts[0].Content);
		Assert.Equal("b", layout.Texts[1].Content);
		Assert.True(layout.Texts[1].Y > layout.Texts[0].Y);
	}

	[Fact]
	public void EscapedNewlinesSplitLinesAndPreserveEscapedBackslashes()
	{
		var crlf = RichTextLayout.Build(_batch, Parse(@"a\r\nb"), 24);

		Assert.Equal(2, crlf.Texts.Count);
		Assert.Equal("a", crlf.Texts[0].Content);
		Assert.Equal("b", crlf.Texts[1].Content);
		Assert.True(crlf.Texts[1].Y > crlf.Texts[0].Y);

		var literal = RichTextLayout.Build(_batch, Parse(@"a\\nb"), 24);

		Assert.Equal(@"a\nb", Assert.Single(literal.Texts).Content);
	}

	[Fact]
	public void LineSpacingDoesNotAffectSingleLineHeightAndAddsSpaceBetweenLines()
	{
		var single = RichTextLayout.Build(_batch, Parse("自定义"), 24);
		var twoLinesTight = RichTextLayout.Build(_batch, Parse("自定义\n遭遇战"), 24, lineSpacing: 0f);
		var twoLinesDefault = RichTextLayout.Build(_batch, Parse("自定义\n遭遇战"), 24);

		Assert.Equal(_batch.MeasureText("自定义", 24).Y, single.Size.Y, 2);
		Assert.Equal(
			twoLinesTight.Size.Y + RichTextLayout.DefaultLineSpacing(24),
			twoLinesDefault.Size.Y,
			2);
	}
}
