using System;
using System.Text.Json;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game.Maps;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class MapTests
{
	private static JsonSerializerOptions Options => SchemaRegistry.DefaultOptions;

	[Fact]
	public void SizeFollowsTileGrid()
	{
		var map = new Map(5, 3);

		Assert.Equal(5, map.Width);
		Assert.Equal(3, map.Height);
		Assert.Equal(0, map.Tiles[4, 2]);
	}

	[Fact]
	public void RoundTripPreservesEveryTile()
	{
		var map = new Map(4, 3);
		for (var x = 0; x < map.Width; x++)
		for (var y = 0; y < map.Height; y++)
		{
			map.Tiles[x, y] = (ushort)(x * 10 + y + 1);
		}

		var json = JsonSerializer.Serialize(map, Options);
		var restored = JsonSerializer.Deserialize<Map>(json, Options);
		Assert.Equal(map.Width, restored.Width);
		Assert.Equal(map.Height, restored.Height);

		for (var x = 0; x < map.Width; x++)
		for (var y = 0; y < map.Height; y++)
		{
			Assert.Equal(map.Tiles[x, y], restored.Tiles[x, y]);
		}
	}

	[Fact]
	public void RoundTripPreservesTilesets()
	{
		var map = new Map(2, 2);
		map.Tilesets.Add(new TileSetData { TileSet = "testTile", FirstGid = 7 });

		var json = JsonSerializer.Serialize(map, Options);
		var restored = JsonSerializer.Deserialize<Map>(json, Options);
		var tileset = Assert.Single(restored.Tilesets);
		Assert.Equal("testTile", tileset.TileSet);
		Assert.Equal(7, tileset.FirstGid);
	}

	[Fact]
	public void ConverterRejectsTruncatedPayload()
	{
		var map = new Map(2, 2);
		var json = JsonSerializer.Serialize(map, Options);

		var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
		node["tiles"] = "AAAA";
		var broken = node.ToJsonString();

		Assert.ThrowsAny<Exception>(() => JsonSerializer.Deserialize<Map>(broken, Options));
	}
}
