using System.IO;
using System.Linq;
using EdgeOfPlain.Core;
using EdgeOfPlain.Core.Content;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Definitions.Traits;
using EdgeOfPlain.Core.Framework.Resources;
using FixedMathSharp;
using Xunit;
using Zio;

namespace EdgeOfPlain.Tests;

public sealed class CoreAssetsTests
{
	[Fact]
	public void BootstrapFolderIsHiddenFromTheContentPipeline()
	{
		Assert.False(CoreAssets.Content.DirectoryExists(new UPath("/Misc")));
		Assert.False(CoreAssets.Content.DirectoryExists(new UPath("/Preload")));
		Assert.False(CoreAssets.Content.FileExists(new UPath("/Misc/Fonts/SourceHanSansSC-Bold.otf")));
		Assert.False(CoreAssets.Content.FileExists(new UPath("/Misc/Fonts/SourceHanSans-Light.otf")));
	}

	[Fact]
	public void BootstrapFolderIsAvailableOutsideTheContentPipeline()
	{
		Assert.True(CoreAssets.Bootstrap.DirectoryExists(new UPath("/Preload/Fonts")));
		Assert.True(CoreAssets.Bootstrap.FileExists(new UPath("/Preload/Fonts/zpix.ttf")));
	}

	[Fact]
	public void ContentAssetsAreUnaffected()
	{
		Assert.True(CoreAssets.Content.FileExists(new UPath("/Contents/Tilesets/testTile.toml")));
		Assert.False(CoreAssets.Bootstrap.FileExists(new UPath("/Contents/Tilesets/testTile.toml")));
	}

	[Fact]
	public void EngineImportSidecarsAreNotEmbedded()
	{
		Assert.False(CoreAssets.Bootstrap.FileExists(new UPath("/Preload/Fonts/zpix.ttf.import")));
	}

	[Fact]
	public void BuiltInContentTomlFilesDeserializeSuccessfully()
	{
		CoreBootstrap.RegisterDefaultTomlConverters();
		foreach (var type in new Base().RegisterTypes!) RegistryProbes.Ensure(type);
		ContentSerializer.ResetOptions();

		var files = CoreAssets.Content.EnumeratePaths(new UPath("/Contents"), "*.toml", SearchOption.AllDirectories)
			.ToArray();
		Assert.NotEmpty(files);

		EntityDef? testUnit = null;
		foreach (var file in files)
		{
			var text = CoreAssets.Content.ReadAllText(file);
			var definition = ContentSerializer.Deserialize<ContentDef>(text);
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