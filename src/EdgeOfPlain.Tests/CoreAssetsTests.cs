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
		Assert.True(BaseAssets.Content.FileExists(new UPath("/Contents/Tilesets/testTile.json")));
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
	public void BuiltInContentJsonFilesDeserializeSuccessfully()
	{
		var schema = new SchemaRegistry().RegisterDefaultConverters();
		foreach (var type in new BaseMod().RegisterTypes!) schema.RegisterType(type);
		schema.Refresh();

		var files = BaseAssets.Content.EnumeratePaths(new UPath("/Contents"), "*.json", SearchOption.AllDirectories)
			.ToArray();
		Assert.NotEmpty(files);

		EntityDef? testUnit = null;
		EntityDef? baseInfantry = null;
		EntityDef? mobileBase = null;
		EntityDef? buildingCore = null;
		foreach (var file in files)
		{
			var text = BaseAssets.Content.ReadAllText(file);
			var definition = ContentSerializer.Deserialize<ContentDef>(text, schema);
			Assert.NotNull(definition);
			if (definition is EntityDef { Id: "testUnit" } entity) testUnit = entity;
			else if (definition is EntityDef { Id: "nns-baseInfantry" } infantry) baseInfantry = infantry;
			else if (definition is EntityDef { Id: "nns-mobileBase" } baseVehicle) mobileBase = baseVehicle;
			else if (definition is EntityDef { Id: "nns-buildingCore" } core) buildingCore = core;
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

		Assert.NotNull(mobileBase);
		Assert.Equal("Textures/Units/Union/union#Vehicles/mobileBase", mobileBase.Texture);
		Assert.Equal(38, mobileBase.Radius);
		Assert.Equal(800, mobileBase.MaxHealth);

		var baseMovement = Assert.Single(mobileBase.Traits.OfType<MovementTrait>());
		Assert.True(baseMovement.AlignBeforeTurn);

		var baseTurrets = Assert.Single(mobileBase.Traits.OfType<TurretsTrait>());
		var baseTurret = Assert.Single(baseTurrets.Turrets);
		Assert.Equal("", baseTurret.Texture);
		Assert.Equal(new Vector2d((Fixed64)(-16), Fixed64.Zero), baseTurret.Offset);
		Assert.Equal(Vector2d.Zero, baseTurret.MuzzleOffset);
		Assert.False(baseTurret.LockToHost);
		Assert.True(baseTurret.CanFireWhileMoving);
		Assert.NotNull(baseTurret.Projectile);
		Assert.Equal("Textures/Bullets/bullets#missile", baseTurret.Projectile.Texture);
		Assert.NotNull(baseTurret.Projectile.Trail);
		Assert.Equal("Textures/Effects/effects#smokePuff", baseTurret.Projectile.Trail.Texture);
		Assert.Equal(12, baseTurret.Projectile.Trail.FrameWidth);
		Assert.Equal(12, baseTurret.Projectile.Trail.FrameHeight);
		Assert.Equal(4, baseTurret.Projectile.Trail.FrameCount);
		Assert.Equal(new Vector2d((Fixed64)(-8), Fixed64.Zero), baseTurret.Projectile.Trail.Offset);
		var verticalMissile = Assert.IsType<VerticalMissileDeliveryDef>(baseTurret.Projectile.Delivery);
		Assert.Equal((Fixed64)260, verticalMissile.Speed);
		Assert.Equal((Fixed64)16, verticalMissile.LaunchSpeed);
		Assert.Equal((Fixed64)0.35, verticalMissile.AscentDuration);
		Assert.Equal((Fixed64)72, verticalMissile.DiveDistance);
		Assert.Single(baseTurret.Projectile.Traits.OfType<AreaDamageProjectileTrait>());

		var baseAnimation = Assert.Single(mobileBase.Traits.OfType<AnimationTrait>());
		Assert.Equal(96, baseAnimation.FrameWidth);
		Assert.Equal(96, baseAnimation.FrameHeight);
		Assert.Equal(4, baseAnimation.Columns);
		Assert.Equal([0], baseAnimation.Clips["idle"].Frames);
		Assert.Equal([0, 1, 2, 3], baseAnimation.Clips["move"].Frames);
		Assert.False(baseAnimation.Clips.ContainsKey("attack"));

		Assert.NotNull(buildingCore);
		Assert.Equal("Textures/Units/Union/union#Cores/buildingCore", buildingCore.Texture);
		Assert.Equal(14, buildingCore.Radius);
		Assert.Equal(300, buildingCore.MaxHealth);
		Assert.Equal(PassageMask.Ground | PassageMask.Water, buildingCore.PlacementMask);

		var coreMovement = Assert.Single(buildingCore.Traits.OfType<MovementTrait>());
		Assert.Equal(PassageMask.Ground | PassageMask.Water, coreMovement.Passage);
		Assert.True(coreMovement.AutoTrackSurfaceLayer);
		Assert.False(coreMovement.AlignBeforeTurn);

		var coreVision = Assert.Single(buildingCore.Traits.OfType<VisionTrait>());
		Assert.Equal((Fixed64)256, coreVision.Range);
		Assert.Empty(buildingCore.Traits.OfType<TurretsTrait>());

		var coreAnimation = Assert.Single(buildingCore.Traits.OfType<AnimationTrait>());
		Assert.Equal(32, coreAnimation.FrameWidth);
		Assert.Equal(32, coreAnimation.FrameHeight);
		Assert.Equal(4, coreAnimation.Columns);
		Assert.Equal([0, 1, 2, 3], coreAnimation.Clips["idle"].Frames);
		Assert.Equal([0, 1, 2, 3], coreAnimation.Clips["move"].Frames);

		Assert.Contains("Cores/buildingCore", BaseAssets.Content.ReadAllText(new UPath("/Textures/Units/Union/union.atlas")));
	}

	[Fact]
	public void OverlayContentOverridesAddsPreservesAndIgnoresImport()
	{
		var tempRoot = Path.Combine(Path.GetTempPath(), "EdgeOfPlain.OverlayTests", System.Guid.NewGuid().ToString("N"));
		var tilesetsDir = Path.Combine(tempRoot, "Contents", "Tilesets");
		Directory.CreateDirectory(tilesetsDir);

		try
		{
			var overridePath = Path.Combine(tilesetsDir, "testTile.json");
			var addedPath = Path.Combine(tilesetsDir, "diskOnlyTile.json");
			var importPath = Path.Combine(tilesetsDir, "ignored.json.import");
			File.WriteAllText(overridePath, """{ "type": "tileset", "id": "testTile", "width": 64, "height": 64, "texture": "Textures/Tiles/testTile#main" }""");
			File.WriteAllText(addedPath, """{ "type": "tileset", "id": "diskOnlyTile", "width": 32, "height": 32, "texture": "Textures/Tiles/testTile#main" }""");
			File.WriteAllText(importPath, "ignored");

			using (var overlay = BaseAssets.CreateOverlayContent(tempRoot))
			{
				Assert.True(overlay.FileExists(new UPath("/Contents/Tilesets/testTile.json")));
				Assert.Contains("\"width\": 64", overlay.ReadAllText(new UPath("/Contents/Tilesets/testTile.json")));

				Assert.True(overlay.FileExists(new UPath("/Contents/Tilesets/diskOnlyTile.json")));
				Assert.False(overlay.FileExists(new UPath("/Contents/Tilesets/ignored.json.import")));

				// Embedded-only files stay visible (e.g. merged resraw atlases).
				Assert.True(overlay.FileExists(new UPath("/Bundlers/en.ftl")));

				var enumerated = overlay.EnumerateFiles(new UPath("/Contents/Tilesets"), "*", SearchOption.AllDirectories)
					.Select(path => path.FullName)
					.ToArray();
				Assert.Contains("/Contents/Tilesets/testTile.json", enumerated);
				Assert.Contains("/Contents/Tilesets/diskOnlyTile.json", enumerated);
				Assert.DoesNotContain("/Contents/Tilesets/ignored.json.import", enumerated);
			}

			// Disposing the overlay must never dispose BaseAssets.Content.
			Assert.True(BaseAssets.Content.FileExists(new UPath("/Contents/Tilesets/testTile.json")));
		}
		finally
		{
			if (Directory.Exists(tempRoot))
				Directory.Delete(tempRoot, recursive: true);
		}
	}
}