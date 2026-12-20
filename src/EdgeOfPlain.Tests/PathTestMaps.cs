using System;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.Tests;

internal static class PathTestMaps
{
	public const int GroundKind = 0;
	public const int WaterKind = 1;
	public const int CliffKind = 2;
	public const int PondKind = 3;
	public const int MudKind = 4;

	public static void RegisterTerrains(GameContent content)
	{
		if (content.Store.Get<TerrainDef>("ground") is not null) return;

		content.Store.Add(new TerrainDef("ground")
		{
			SourceMod = TestMods.Base,
			Passage = PassageMask.Ground | PassageMask.Air,
			MoveCost = 1,
		});
		content.Store.Add(new TerrainDef("water")
		{
			SourceMod = TestMods.Base,
			Passage = PassageMask.Water | PassageMask.Air,
			MoveCost = 3,
		});
		content.Store.Add(new TerrainDef("cliff")
		{
			SourceMod = TestMods.Base,
			Passage = PassageMask.Cliff,
			MoveCost = 0,
		});
		content.Store.Add(new TerrainDef("pond")
		{
			SourceMod = TestMods.Base,
			Passage = PassageMask.Water,
			MoveCost = 3,
		});
		content.Store.Add(new TerrainDef("mud")
		{
			SourceMod = TestMods.Base,
			Passage = PassageMask.Ground,
			MoveCost = 4,
		});
	}

	public static GameMap Build(int width, int height, Func<int, int, int> kind, GameContent? content = null)
	{
		content ??= GameContent.CreateDefault();
		RegisterTerrains(content);

		if (content.Store.Get<TilesetDef>("pathTiles") is null)
		{
			var tileset = new TilesetDef("pathTiles")
			{
				SourceMod = TestMods.Base,
				Width = 16,
				Height = 80,
				TileWidth = 16,
				TileHeight = 16,
				TileData =
				{
					["0"] = new TileData { Terrain = "ground" },
					["1"] = new TileData { Terrain = "water" },
					["2"] = new TileData { Terrain = "cliff" },
					["3"] = new TileData { Terrain = "pond" },
					["4"] = new TileData { Terrain = "mud" },
				},
			};
			content.Store.Add(tileset);
		}

		var map = new Map(width, height);
		map.Tilesets.Add(new TileSetData { TileSet = "pathTiles", FirstGid = 1 });

		for (var y = 0; y < height; y++)
		{
			for (var x = 0; x < width; x++)
			{
				var tileKind = kind(x, y);
				if (tileKind < 0 || tileKind > 4) tileKind = GroundKind;
				map.Tiles[x, y] = (ushort)(1 + tileKind);
			}
		}

		return GameMap.Build(map, content);
	}
}