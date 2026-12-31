using System.IO;
using System.Linq;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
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
		Assert.False(BaseAssets.Content.FileExists(new UPath("/Preload/Fonts/zpix.ttf")));
		Assert.False(BaseAssets.Content.FileExists(new UPath("/Themes/default.toml")));
		Assert.False(BaseAssets.Content.FileExists(new UPath("/UI/mainMenu.ui.xml")));
		Assert.False(BaseAssets.Content.FileExists(new UPath("/Textures/Ui/normal.png")));
	}

	[Fact]
	public void ContentAssetsArePresent()
	{
		Assert.True(BaseAssets.Content.FileExists(new UPath("/Contents/Tilesets/testTile.toml")));
		Assert.True(BaseAssets.Content.FileExists(new UPath("/Textures/Tiles/testTile.png")));
		Assert.True(BaseAssets.Content.FileExists(new UPath("/Themes/example.toml")));
		Assert.True(BaseAssets.Content.FileExists(new UPath("/Textures/Ui/example.png")));
		Assert.True(BaseAssets.Content.FileExists(new UPath("/Textures/Ui/example.atlas")));
		Assert.True(BaseAssets.Content.FileExists(new UPath("/UI/exampleHud.ui.xml")));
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
		EntityDef? baseInfantry = null;
		foreach (var file in files)
		{
			var text = BaseAssets.Content.ReadAllText(file);
			var definition = ContentSerializer.Deserialize<ContentDef>(text, schema);
			Assert.NotNull(definition);
			if (definition is EntityDef { Id: "testUnit" } entity) testUnit = entity;
			else if (definition is EntityDef { Id: "nns-baseInfantry" } infantry) baseInfantry = infantry;
		}

		Assert.NotNull(testUnit);
		var movement = Assert.Single(testUnit.Traits.OfType<MovementTrait>());
		Assert.Equal((Fixed64)120, movement.MaxVelocity);
		Assert.Equal((Fixed64)70, movement.Acceleration);
		Assert.Equal((Fixed64)5, movement.RotationalVelocity);

		Assert.NotNull(baseInfantry);
		Assert.Equal("Textures/Units/Union/union#Infantries/infantry", baseInfantry.Texture);
		Assert.Equal(10, baseInfantry.Radius);

		var turretsTrait = Assert.Single(baseInfantry.Traits.OfType<TurretsTrait>());
		var turret = Assert.Single(turretsTrait.Turrets);
		Assert.Equal(new Vector2d((Fixed64)9, (Fixed64)2.5), turret.MuzzleOffset);
		Assert.True(turret.LockToHost);
		Assert.False(turret.CanFireWhileMoving);
		Assert.NotNull(turret.Projectile);
		Assert.Equal("Textures/Bullets/bullets#rifle", turret.Projectile.Texture);
		Assert.IsType<FlightDeliveryDef>(turret.Projectile.Delivery);

		var animationTrait = Assert.Single(baseInfantry.Traits.OfType<AnimationTrait>());
		Assert.Equal(24, animationTrait.FrameWidth);
		Assert.Equal(24, animationTrait.FrameHeight);
		Assert.Equal(4, animationTrait.Columns);
		Assert.Equal([0], animationTrait.Clips["idle"].Frames);
		Assert.Equal([0, 1, 0, 2], animationTrait.Clips["move"].Frames);
		Assert.Equal([3], animationTrait.Clips["attack"].Frames);
	}

	[Fact]
	public void OverlayContentOverridesAddsPreservesAndIgnoresImport()
	{
		var tempRoot = Path.Combine(Path.GetTempPath(), "EdgeOfPlain.OverlayTests", System.Guid.NewGuid().ToString("N"));
		var tilesetsDir = Path.Combine(tempRoot, "Contents", "Tilesets");
		Directory.CreateDirectory(tilesetsDir);

		try
		{
			var overridePath = Path.Combine(tilesetsDir, "testTile.toml");
			var addedPath = Path.Combine(tilesetsDir, "diskOnlyTile.toml");
			var importPath = Path.Combine(tilesetsDir, "ignored.toml.import");
			File.WriteAllText(overridePath, "type = \"tileset\"\nid = \"testTile\"\nwidth = 64\nheight = 64\ntexture = \"Textures/Tiles/testTile#main\"\n");
			File.WriteAllText(addedPath, "type = \"tileset\"\nid = \"diskOnlyTile\"\nwidth = 32\nheight = 32\ntexture = \"Textures/Tiles/testTile#main\"\n");
			File.WriteAllText(importPath, "ignored");

			using (var overlay = BaseAssets.CreateOverlayContent(tempRoot))
			{
				Assert.True(overlay.FileExists(new UPath("/Contents/Tilesets/testTile.toml")));
				Assert.Contains("width = 64", overlay.ReadAllText(new UPath("/Contents/Tilesets/testTile.toml")));

				Assert.True(overlay.FileExists(new UPath("/Contents/Tilesets/diskOnlyTile.toml")));
				Assert.False(overlay.FileExists(new UPath("/Contents/Tilesets/ignored.toml.import")));

				// Embedded-only files stay visible (e.g. merged resraw atlases).
				Assert.True(overlay.FileExists(new UPath("/Bundlers/en.ftl")));

				var enumerated = overlay.EnumerateFiles(new UPath("/Contents/Tilesets"), "*", SearchOption.AllDirectories)
					.Select(path => path.FullName)
					.ToArray();
				Assert.Contains("/Contents/Tilesets/testTile.toml", enumerated);
				Assert.Contains("/Contents/Tilesets/diskOnlyTile.toml", enumerated);
				Assert.DoesNotContain("/Contents/Tilesets/ignored.toml.import", enumerated);
			}

			// Disposing the overlay must never dispose BaseAssets.Content.
			Assert.True(BaseAssets.Content.FileExists(new UPath("/Contents/Tilesets/testTile.toml")));
		}
		finally
		{
			if (Directory.Exists(tempRoot))
				Directory.Delete(tempRoot, recursive: true);
		}
	}
}