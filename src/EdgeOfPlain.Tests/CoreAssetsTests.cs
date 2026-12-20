using System.IO;
using System.Linq;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Serialization;
using FixedMathSharp;
using Xunit;
using Zio;

namespace EdgeOfPlain.Tests;

public sealed class CoreAssetsTests
{
	[Fact]
	public void ClientOnlyFoldersAreHiddenFromBaseAssets()
	{
		Assert.False(BaseAssets.Content.DirectoryExists(new UPath("/Misc")));
		Assert.False(BaseAssets.Content.DirectoryExists(new UPath("/Preload")));
		Assert.False(BaseAssets.Content.DirectoryExists(new UPath("/Themes")));
		Assert.False(BaseAssets.Content.DirectoryExists(new UPath("/UI")));
		Assert.False(BaseAssets.Content.DirectoryExists(new UPath("/Textures/Ui")));
		Assert.False(BaseAssets.Content.FileExists(new UPath("/Preload/Fonts/zpix.ttf")));
	}

	[Fact]
	public void ContentAssetsArePresent()
	{
		Assert.True(BaseAssets.Content.FileExists(new UPath("/Contents/Tilesets/testTile.toml")));
		Assert.True(BaseAssets.Content.FileExists(new UPath("/Textures/Tiles/testTile.png")));
		Assert.True(BaseAssets.Content.FileExists(new UPath("/Bundlers/en.ftl")));

		var baseEn = BaseAssets.Content.ReadAllText(new UPath("/Bundlers/en.ftl"));
		Assert.Contains("error-trigger-spawn-unit-missing-entity", baseEn);
		Assert.DoesNotContain("error-mod-", baseEn);
		Assert.DoesNotContain("multiplayer =", baseEn);
	}

	[Fact]
	public void EngineImportSidecarsAreNotEmbedded()
	{
		Assert.False(BaseAssets.Content.FileExists(new UPath("/Textures/Tiles/testTile.png.import")));
	}

	[Fact]
	public void BuiltInContentTomlFilesDeserializeSuccessfully()
	{
		var schema = new SchemaRegistry().RegisterDefaultConverters();
		foreach (var type in new BaseMod().RegisterTypes!) schema.RegisterType(type);
		schema.Refresh();

		var files = BaseAssets.Content.EnumeratePaths(new UPath("/Contents"), "*.toml", SearchOption.AllDirectories)
			.ToArray();
		Assert.NotEmpty(files);

		EntityDef? testUnit = null;
		foreach (var file in files)
		{
			var text = BaseAssets.Content.ReadAllText(file);
			var definition = ContentSerializer.Deserialize<ContentDef>(text, schema);
			Assert.NotNull(definition);
			if (definition is EntityDef { Id: "testUnit" } entity) testUnit = entity;
		}

		Assert.NotNull(testUnit);
		var movement = Assert.Single(testUnit.Traits.OfType<MovementTrait>());
		Assert.Equal((Fixed64)120, movement.MaxVelocity);
		Assert.Equal((Fixed64)70, movement.Acceleration);
		Assert.Equal((Fixed64)5, movement.RotationalVelocity);
	}
}