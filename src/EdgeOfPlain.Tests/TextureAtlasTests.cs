using EdgeOfPlain.Core.Framework.Resources;
using Tomlyn;
using Xunit;
using Zio;

namespace EdgeOfPlain.Tests;

public sealed class TextureAtlasTests
{
	[Fact]
	public void ParsesSpritesFromSampleAsset()
	{
		var atlas = TextureAtlas.Parse(CoreAssets.Content.ReadAllText(new UPath("/Textures/Tiles/testTile.atlas")));

		var sprite = Assert.Single(atlas.Sprites);
		Assert.Equal("main", sprite.Id);
		Assert.Equal(0, sprite.X);
		Assert.Equal(0, sprite.Y);
		Assert.Equal(128, sprite.Width);
		Assert.Equal(64, sprite.Height);
	}

	[Fact]
	public void RejectsAtlasWithoutSprites()
	{
		Assert.Throws<TomlException>(() => TextureAtlas.Parse(""));
	}

	[Fact]
	public void ParsesPagesAndPerSpritePageIndex()
	{
		var atlas = TextureAtlas.Parse("""
		                                pages = ["atlas_0.png", "atlas_1.png"]

		                                [[sprite]]
		                                id = "second"
		                                page = 1
		                                x = 0
		                                y = 0
		                                width = 2
		                                height = 3
		                                """);

		Assert.Equal(new[] { "atlas_0.png", "atlas_1.png" }, atlas.Pages);

		var sprite = Assert.Single(atlas.Sprites);
		Assert.Equal(1, sprite.Page);
	}

	[Fact]
	public void DefaultsToNoPagesAndPageZero()
	{
		var atlas = TextureAtlas.Parse(CoreAssets.Content.ReadAllText(new UPath("/Textures/Tiles/testTile.atlas")));

		Assert.Empty(atlas.Pages);
		Assert.Equal(0, atlas.Sprites[0].Page);
	}
}