using System.Reflection;
using EdgeOfPlain.Client.Rendering.RichText;
using EdgeOfPlain.Core.Framework.Graphics;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class RichTextParserTests
{
	[Fact]
	public void PlainTextUsesWhiteByDefault()
	{
		var span = Assert.Single(RichTextParser.Parse("Plain text"));

		Assert.Equal(RichTextSpanKind.Text, span.Kind);
		Assert.Equal("Plain text", span.Content);
		Assert.Equal(ColorF.White, span.Color);
	}

	[Fact]
	public void ColorTagChangesFollowingTextUntilItCloses()
	{
		var spans = RichTextParser.Parse("a[red]b[/red]c");

		Assert.Collection(
			spans,
			span =>
			{
				Assert.Equal("a", span.Content);
				Assert.Equal(ColorF.White, span.Color);
			},
			span =>
			{
				Assert.Equal("b", span.Content);
				Assert.Equal(ColorF.Red, span.Color);
			},
			span =>
			{
				Assert.Equal("c", span.Content);
				Assert.Equal(ColorF.White, span.Color);
			});
	}

	[Fact]
	public void NestedColorsRestoreTheOuterColor()
	{
		var spans = RichTextParser.Parse("[red]a[skyblue]b[/skyblue]c[/red]d");

		Assert.Collection(
			spans,
			span => Assert.Equal((RichTextSpanKind.Text, "a", ColorF.Red), (span.Kind, span.Content, span.Color)),
			span => Assert.Equal((RichTextSpanKind.Text, "b", ColorF.SkyBlue), (span.Kind, span.Content, span.Color)),
			span => Assert.Equal((RichTextSpanKind.Text, "c", ColorF.Red), (span.Kind, span.Content, span.Color)),
			span => Assert.Equal((RichTextSpanKind.Text, "d", ColorF.White), (span.Kind, span.Content, span.Color)));
	}

	[Fact]
	public void ResetTagRestoresTheDefaultColor()
	{
		var spans = RichTextParser.Parse("[red]a[/]b");

		Assert.Equal(ColorF.Red, spans[0].Color);
		Assert.Equal(ColorF.White, spans[1].Color);
		Assert.Equal("b", spans[1].Content);
	}

	[Fact]
	public void ColorNamesAreCaseInsensitive()
	{
		var span = Assert.Single(RichTextParser.Parse("[lIgHtGrAy]x"));

		Assert.Equal(ColorF.LightGray, span.Color);
	}

	[Fact]
	public void HexColorIsParsed()
	{
		var span = Assert.Single(RichTextParser.Parse("[#102030]x"));

		Assert.Equal(new ColorF(0x10, 0x20, 0x30, 0xFF), span.Color);
	}

	[Fact]
	public void HexColorWithAlphaIsParsed()
	{
		var span = Assert.Single(RichTextParser.Parse("[#10203040]x"));

		Assert.Equal(new ColorF(0x10, 0x20, 0x30, 0x40), span.Color);
	}

	[Fact]
	public void UnknownHexColorStaysLiteral()
	{
		var span = Assert.Single(RichTextParser.Parse("[#GGGGGG]x"));

		Assert.Equal("[#GGGGGG]x", span.Content);
	}

	[Fact]
	public void ClosingTagWithoutOpenColorStaysLiteral()
	{
		var span = Assert.Single(RichTextParser.Parse("[/red]x"));

		Assert.Equal("[/red]x", span.Content);
	}

	[Fact]
	public void UnknownTagStaysLiteral()
	{
		var span = Assert.Single(RichTextParser.Parse("[bold]x[/bold]"));

		Assert.Equal("[bold]x[/bold]", span.Content);
	}

	[Fact]
	public void UnterminatedTagStaysLiteral()
	{
		var span = Assert.Single(RichTextParser.Parse("a[red"));

		Assert.Equal("a[red", span.Content);
	}

	[Fact]
	public void DoubleBracketIsAnEscapedBracket()
	{
		var span = Assert.Single(RichTextParser.Parse("[[red]"));

		Assert.Equal("[red]", span.Content);
	}

	[Fact]
	public void ImageTagProducesAnImageSpan()
	{
		var spans = RichTextParser.Parse("a[img=icon_1]b");

		Assert.Collection(
			spans,
			span => Assert.Equal((RichTextSpanKind.Text, "a"), (span.Kind, span.Content)),
			span => Assert.Equal((RichTextSpanKind.Image, "icon_1"), (span.Kind, span.Content)),
			span => Assert.Equal((RichTextSpanKind.Text, "b"), (span.Kind, span.Content)));
	}

	[Fact]
	public void ImageTagWithEmptyIdStaysLiteral()
	{
		var span = Assert.Single(RichTextParser.Parse("[img=]"));

		Assert.Equal("[img=]", span.Content);
	}

	[Fact]
	public void PaletteContainsEveryColorFStaticMember()
	{
		var count = 0;

		foreach (var property in typeof(ColorF).GetProperties(BindingFlags.Public | BindingFlags.Static))
		{
			if (property.PropertyType != typeof(ColorF) || property.GetIndexParameters().Length != 0) continue;

			count++;
			Assert.True(RichTextPalette.Colors.ContainsKey(property.Name), property.Name);
			Assert.Equal((ColorF)property.GetValue(null)!, RichTextPalette.Colors[property.Name]);
		}

		Assert.True(count >= 40, $"ColorF should expose at least 40 colors but found {count}");
	}

	[Fact]
	public void PaletteResolvesHexAndNamedColors()
	{
		Assert.True(RichTextPalette.TryParse("red", out var named));
		Assert.Equal(ColorF.Red, named);

		Assert.True(RichTextPalette.TryParse("#102030", out var hex));
		Assert.Equal(new ColorF(0x10, 0x20, 0x30, 0xFF), hex);

		Assert.False(RichTextPalette.TryParse("not-a-color", out _));
	}

	[Fact]
	public void ParseWithExplicitDefaultColorUsesIt()
	{
		var spans = RichTextParser.Parse("a[red]b[/red]c", ColorF.Blue);

		Assert.Equal(ColorF.Blue, spans[0].Color);
		Assert.Equal(ColorF.Red, spans[1].Color);
		Assert.Equal(ColorF.Blue, spans[2].Color);
	}
}
