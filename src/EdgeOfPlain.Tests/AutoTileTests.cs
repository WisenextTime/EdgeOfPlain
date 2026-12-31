using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods.Loading;
using Tomlyn;
using Tomlyn.Serialization;
using Xunit;
using Zio;

namespace EdgeOfPlain.Tests;

public sealed class AutoTileTests
{
	[Fact]
	public void CanonicalBlob47MasksAreSortedAndUnique()
	{
		var masks = AutoTileBitmask.CanonicalBlob47Masks;
		Assert.Equal(47, masks.Length);
		Assert.Equal(0, masks[0]);
		Assert.Equal(255, masks[46]);

		for (var i = 1; i < masks.Length; i++)
			Assert.True(masks[i - 1] < masks[i]);

		// Diagonal bits without adjacent cardinals must collapse to the cardinal-only mask.
		Assert.Equal(0, AutoTileBitmask.NormalizeBlobMask(AutoTileBitmask.BlobNE | AutoTileBitmask.BlobSW));
		Assert.Equal(AutoTileBitmask.ResolveBlob47(0), AutoTileBitmask.ResolveBlob47(AutoTileBitmask.BlobNE));
		Assert.Equal(46, AutoTileBitmask.ResolveBlob47(255));
		Assert.Equal(15, AutoTileBitmask.ResolveCardinal16(0b1111));
	}

	[Fact]
	public void Blob47AutoTileResolvesConnectivityEdgeClampInteriorAndPreservesTerrainAndExport()
	{
		var content = GameContent.CreateDefault();
		content.Store.Add(new TerrainDef("ground") { SourceMod = TestMods.Base, Passage = PassageMask.Ground | PassageMask.Air });
		content.Store.Add(new TerrainDef("cliff") { SourceMod = TestMods.Base, Passage = PassageMask.Cliff | PassageMask.Air });

		var tileset = new TilesetDef("auto")
		{
			SourceMod = TestMods.Base,
			Width = 32 * 32,
			Height = 32 * 4,
			TileData =
			{
				["0"] = new TileData { Terrain = "ground", Group = "land" },
				["64"] = new TileData
				{
					Terrain = "cliff",
					Group = "cliff",
					AutoTile = new AutoTileDef
					{
						Mode = AutoTileMode.Blob47,
						BaseTile = 64,
						ClampToEdge = true,
						InteriorRandom = [110, 111],
					},
				},
			},
		};
		content.Store.Add(tileset);

		var map = new Map(5, 5);
		map.Tilesets.Add(new TileSetData { TileSet = "auto", FirstGid = 1 });
		for (var y = 0; y < 5; y++)
		for (var x = 0; x < 5; x++)
			map.Tiles[x, y] = 1;

		// 3x3 cliff island at (1..3, 1..3)
		for (var y = 1; y <= 3; y++)
		for (var x = 1; x <= 3; x++)
			map.Tiles[x, y] = 65;

		var gameMap = GameMap.Build(map, content);

		// Center (2,2) is fully surrounded -> interior variant (110 or 111)
		var center = gameMap.GetTile(2, 2);
		Assert.InRange(center.LocalId, 110, 111);
		Assert.Equal("cliff", center.Terrain?.Id);
		Assert.False(gameMap.IsPassable(2, 2, PassageMask.Ground));
		Assert.True(gameMap.IsPassable(2, 2, PassageMask.Cliff));

		// Corner (1,1) connects only to E, SE, S -> canonical mask
		var cornerMask = AutoTileBitmask.BlobE | AutoTileBitmask.BlobSE | AutoTileBitmask.BlobS;
		var corner = gameMap.GetTile(1, 1);
		Assert.Equal(64 + AutoTileBitmask.ResolveBlob47(cornerMask), corner.LocalId);

		// Export preserves original un-resolved GIDs
		var exported = gameMap.Export();
		Assert.Equal(65, exported.Tiles[2, 2]);
		Assert.Equal(65, exported.Tiles[1, 1]);
	}

	[Fact]
	public void TransitionsResolveDirectShoreCoastalCliffCornersAndPriority()
	{
		var content = GameContent.CreateDefault();
		content.Store.Add(new TerrainDef("ground") { SourceMod = TestMods.Base, Passage = PassageMask.Ground | PassageMask.Air });
		content.Store.Add(new TerrainDef("water") { SourceMod = TestMods.Base, Passage = PassageMask.Water | PassageMask.Air });
		content.Store.Add(new TerrainDef("cliff") { SourceMod = TestMods.Base, Passage = PassageMask.Cliff | PassageMask.Air });
		content.Store.Add(new TileRendererDef("shoreOverlay") { SourceMod = TestMods.Base, ShaderPath = "Shaders/shoreOverlay.glsl", UseTime = true, UseZoom = true });

		var tileset = new TilesetDef("trans")
		{
			SourceMod = TestMods.Base,
			Width = 32 * 32,
			Height = 32 * 4,
			TileData =
			{
				["0"] = new TileData { Terrain = "ground", Group = "grass" },
				["1"] = new TileData { Terrain = "water", Group = "water" },
				["2"] = new TileData { Terrain = "cliff", Group = "grassCliff" },
			},
			Transitions =
			[
				new TileTransitionDef { SourceGroup = "grassCliff", TargetGroups = ["water"], BaseTile = 64, Priority = 50, Renderer = "shoreOverlay" },
				new TileTransitionDef { SourceGroup = "grass", TargetGroups = ["water"], BaseTile = 32, Priority = 40, Renderer = "shoreOverlay" },
			],
		};
		content.Store.Add(tileset);

		var map = new Map(3, 3);
		map.Tilesets.Add(new TileSetData { TileSet = "trans", FirstGid = 1 });
		for (var y = 0; y < 3; y++)
		for (var x = 0; x < 3; x++)
			map.Tiles[x, y] = 2; // water

		map.Tiles[1, 0] = 1; // grass N of center
		map.Tiles[0, 1] = 3; // grassCliff W of center
		map.Tiles[2, 2] = 1; // grass SE diagonal corner of center

		var gameMap = GameMap.Build(map, content);
		var overlays = new List<MapTileOverlay>();
		gameMap.GetTileOverlays(1, 1, overlays);

		// Should emit:
		// 1) grass N cardinal (priority 40, offset 0)
		// 2) grass SE outer corner (priority 40, offset 16)
		// 3) grassCliff W cardinal (priority 50, offset 7 = 8-1)
		Assert.Equal(3, overlays.Count);
		Assert.Equal(32 + 0, overlays[0].LocalId);
		Assert.Equal(40, overlays[0].Priority);
		Assert.Equal("shoreOverlay", overlays[0].Renderer?.Id);

		Assert.Equal(32 + AutoTileBitmask.TransitionCornerSE, overlays[1].LocalId);
		Assert.Equal(64 + (AutoTileBitmask.CardinalWest - 1), overlays[2].LocalId);
		Assert.Equal(50, overlays[2].Priority);

		// Renderers list includes transition renderer even if no base tile uses it
		Assert.Contains(gameMap.Renderers, r => r.Id == "shoreOverlay");
	}

	[Fact]
	public async Task BuiltInTerrainTilesetAndShowcaseMapBuildAndRoundTripSnapshot()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
		});
		var content = session.Content;

		var terrain = content.Store.Get<TilesetDef>("terrain");
		Assert.NotNull(terrain);
		Assert.NotNull(terrain.PaletteTiles);
		Assert.Equal(18, terrain.PaletteTiles.Length);
		Assert.Equal(13, terrain.Transitions.Count);

		var mapToml = BaseAssets.Content.ReadAllText(new UPath("/Map/terrainShowcase.toml"));
		var map = TomlSerializer.Deserialize<Map>(mapToml, content.Schema.Options);
		var gameMap = GameMap.Build(map, content);

		Assert.Equal(64, gameMap.Width);
		Assert.Equal(64, gameMap.Height);

		// Verify showcase map actually contains direct water shore AND coastal cliff overlays
		var overlays = new List<MapTileOverlay>();
		var foundDirectShore = false;
		var foundCoastalCliff = false;
		var foundLavaRim = false;
		for (var y = 0; y < gameMap.Height; y++)
		for (var x = 0; x < gameMap.Width; x++)
		{
			gameMap.GetTileOverlays(x, y, overlays);
			foreach (var o in overlays)
			{
				if (o.LocalId >= 416 && o.LocalId < 544) foundDirectShore = true;
				if (o.LocalId >= 544 && o.LocalId < 672) foundCoastalCliff = true;
				if (o.LocalId >= 704 && o.LocalId < 736) foundLavaRim = true;
			}
		}

		Assert.True(foundDirectShore);
		Assert.True(foundCoastalCliff);
		Assert.True(foundLavaRim);

		using var source = new GameCore(content);
		source.CreateWorld(WorldKey.Primary, gameMap);
		source.Pause();
		var hashBefore = GameSnapshot.ComputeStateHash(source);
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var decoded = await GameSnapshot.DecodeAsync(bytes, content, TestContext.Current.CancellationToken);

		using var target = new GameCore(content);
		target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), content));
		target.Pause();
		decoded.Apply(target);
		var hashAfter = GameSnapshot.ComputeStateHash(target);

		Assert.Equal(hashBefore, hashAfter);
	}

	[Fact]
	public void OpenSidedAndCoastalOnlyCliffsResolveSingleEdgeAndSkipFlushShadows()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
		});
		var content = session.Content;

		// GIDs = 1 + localId
		const ushort grass = 1 + 8;
		const ushort water = 1 + 32;
		const ushort grassHigh = 1 + 49;
		const ushort grassCoastCliff = 1 + 53;
		const ushort grassCliff = 1 + 128;

		// Case 1: Single-edge open cliff (grassHigh N, grassCliff center, grass S)
		var openMap = new Map(3, 3);
		openMap.Tilesets.Add(new TileSetData { TileSet = "terrain", FirstGid = 1 });
		for (var y = 0; y < 3; y++)
		for (var x = 0; x < 3; x++)
			openMap.Tiles[x, y] = y == 0 ? grassHigh : grass;
		openMap.Tiles[0, 1] = grassHigh;
		openMap.Tiles[1, 1] = grassCliff;
		openMap.Tiles[2, 1] = grassHigh;

		var builtOpen = GameMap.Build(openMap, content);
		var expectedOpenMask =
			AutoTileBitmask.BlobN | AutoTileBitmask.BlobNE |
			AutoTileBitmask.BlobE | AutoTileBitmask.BlobW | AutoTileBitmask.BlobNW;
		Assert.Equal(128 + AutoTileBitmask.ResolveBlob47(expectedOpenMask), builtOpen.GetTile(1, 1).LocalId);

		var overlays = new List<MapTileOverlay>();
		builtOpen.GetTileOverlays(1, 0, overlays); // grassHigh to north -> no shadow overlay
		Assert.DoesNotContain(overlays, o => o.LocalId >= 672 && o.LocalId < 704);

		builtOpen.GetTileOverlays(1, 2, overlays); // low grass to south -> cliff drop shadow overlay
		Assert.Contains(overlays, o => o.LocalId >= 672 && o.LocalId < 704);

		// Case 2: Coastal-only cliff (low grass N/E/W, grassCoastCliff center, water S)
		var coastMap = new Map(3, 3);
		coastMap.Tilesets.Add(new TileSetData { TileSet = "terrain", FirstGid = 1 });
		for (var y = 0; y < 3; y++)
		for (var x = 0; x < 3; x++)
			coastMap.Tiles[x, y] = y == 2 ? water : grass;
		coastMap.Tiles[1, 1] = grassCoastCliff;

		var builtCoast = GameMap.Build(coastMap, content);
		Assert.Equal(128 + AutoTileBitmask.ResolveBlob47(expectedOpenMask), builtCoast.GetTile(1, 1).LocalId);

		builtCoast.GetTileOverlays(1, 0, overlays); // flush inland grass -> no shadow overlay
		Assert.DoesNotContain(overlays, o => o.LocalId >= 672 && o.LocalId < 704);

		builtCoast.GetTileOverlays(1, 2, overlays); // water to south -> coastal cliff surf overlay
		Assert.Contains(overlays, o => o.LocalId >= 576 && o.LocalId < 608);

		// Taper end-caps: open cliff with E=grassHigh tapers on SE (128 + 48 + 3 = 179)
		openMap.Tiles[2, 1] = grassHigh;
		var builtOpenTaper = GameMap.Build(openMap, content);
		builtOpenTaper.GetTileOverlays(1, 1, overlays);
		Assert.Contains(overlays, o => o.LocalId == 128 + 48 + AutoTileBitmask.TaperSouthEast && o.Priority == -10);

		// Taper end-caps: coastal cliff with W=grass tapers on SW (128 + 48 + 2 = 178)
		coastMap.Tiles[0, 1] = grass;
		coastMap.Tiles[2, 1] = grass;
		var builtCoastTaper = GameMap.Build(coastMap, content);
		builtCoastTaper.GetTileOverlays(1, 1, overlays);
		Assert.Contains(overlays, o => o.LocalId == 128 + 48 + AutoTileBitmask.TaperSouthWest && o.Priority == -10);
		Assert.Contains(overlays, o => o.LocalId == 128 + 48 + AutoTileBitmask.TaperSouthEast && o.Priority == -10);
	}
}
