using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace EdgeOfPlain.Core.Definitions;

[ContentTypeName("tileset")]
public class TilesetDef(string id) : ContentDef(id)
{
	[JsonRequired]
	public int Width { get; set; }
	[JsonRequired]
	public int Height { get; set; }
	[JsonRequired]
	public string Texture { get; set; } = "";
	public int TileWidth { get; set; } = 32;
	public int TileHeight { get; set; } = 32;

	public int LeftMargin { get; set; } = 0;
	public int TopMargin { get; set; } = 0;
	public int RightMargin { get; set; } = 0;
	public int BottomMargin { get; set; } = 0;

	public int HorizontalSpacing { get; set; } = 0;
	public int VerticalSpacing { get; set; } = 0;

	public Dictionary<string, TileData> TileData { get; set; } = [];
	public int[]? PaletteTiles { get; set; }
	public List<TileTransitionDef> Transitions { get; set; } = [];
}

public struct TileData
{
	public string Terrain
	{
		get => field ?? "ground";
		set;
	}

	public string Renderer
	{
		get => field ?? "";
		set;
	}

	public string Group
	{
		get => field ?? "";
		set;
	}

	public int[]? Animation { get; set; }
	public int[]? Random { get; set; }
	public AutoTileDef? AutoTile { get; set; }
}