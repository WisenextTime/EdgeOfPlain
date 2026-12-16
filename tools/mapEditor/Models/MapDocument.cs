using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media.Imaging;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using Tomlyn.Model;

namespace EdgeOfPlain.MapEditor.Models;

/// <summary>Per-tile content data copied from the tileset definition (mirrors <c>TileData</c>).</summary>
public sealed class TileDataInfo
{
    public string Terrain { get; init; } = "ground";

    public string Renderer { get; init; } = string.Empty;

    public int[]? Random { get; init; }

    public int[]? Animation { get; init; }
}

/// <summary>A tileset definition plus its decoded texture, ready to be drawn by the canvas.</summary>
public sealed class TilesetDocument
{
    public required string Id { get; init; }

    public ushort FirstGid { get; init; }

    public string TexturePath { get; init; } = string.Empty;

    public Bitmap? Image { get; init; }

    public int ImageWidth { get; init; }

    public int ImageHeight { get; init; }

    /// <summary>Pixel origin of this tileset inside the decoded image (non-zero for an atlas sprite).</summary>
    public int ImageOffsetX { get; init; }

    public int ImageOffsetY { get; init; }

    public int TileWidth { get; init; } = 32;

    public int TileHeight { get; init; } = 32;

    public int LeftMargin { get; init; }

    public int TopMargin { get; init; }

    public int RightMargin { get; init; }

    public int BottomMargin { get; init; }

    public int HorizontalSpacing { get; init; }

    public int VerticalSpacing { get; init; }

    public IReadOnlyDictionary<int, TileDataInfo> TileData { get; init; } =
        new Dictionary<int, TileDataInfo>();

    public int Columns => Math.Max(1,
        (ImageWidth - LeftMargin - RightMargin + HorizontalSpacing) / (TileWidth + HorizontalSpacing));

    public int Rows => Math.Max(1,
        (ImageHeight - TopMargin - BottomMargin + VerticalSpacing) / (TileHeight + VerticalSpacing));

    public int TileCount => Columns * Rows;

    /// <summary>Upper bound of the gid range owned by this tileset (exclusive).</summary>
    public int GidEnd => FirstGid + TileCount;

    public bool Contains(ushort gid) => gid != 0 && gid >= FirstGid && gid < GidEnd;

    public int LocalId(ushort gid) => gid - FirstGid;

    public ushort Gid(int localId) => (ushort)(FirstGid + localId);

    public TileDataInfo? GetTileData(int localId) => TileData.GetValueOrDefault(localId);

    /// <summary>Source rectangle of a local tile id inside the tileset texture, in pixels.</summary>
    public PixelRect SourceRect(int localId)
    {
        if (localId < 0 || localId >= TileCount)
        {
            return default;
        }

        var column = localId % Columns;
        var row = localId / Columns;
        var left = ImageOffsetX + LeftMargin + column * (TileWidth + HorizontalSpacing);
        var top = ImageOffsetY + TopMargin + row * (TileHeight + VerticalSpacing);

        return new PixelRect(left, top, TileWidth, TileHeight);
    }

    public static TilesetDocument WithFirstGid(TilesetDocument source, ushort firstGid) => new()
    {
        Id = source.Id,
        FirstGid = firstGid,
        TexturePath = source.TexturePath,
        Image = source.Image,
        ImageWidth = source.ImageWidth,
        ImageHeight = source.ImageHeight,
        ImageOffsetX = source.ImageOffsetX,
        ImageOffsetY = source.ImageOffsetY,
        TileWidth = source.TileWidth,
        TileHeight = source.TileHeight,
        LeftMargin = source.LeftMargin,
        TopMargin = source.TopMargin,
        RightMargin = source.RightMargin,
        BottomMargin = source.BottomMargin,
        HorizontalSpacing = source.HorizontalSpacing,
        VerticalSpacing = source.VerticalSpacing,
        TileData = source.TileData,
    };
}

/// <summary>An opened map: the tile grid, its tilesets, trigger layer and the file it came from.</summary>
public sealed class MapDocument
{
    private readonly ushort[,] _tiles;

    public MapDocument(
        ushort[,] tiles,
        Version mapVersion,
        IEnumerable<RegionDef>? regions = null,
        IEnumerable<VariableDef>? variables = null,
        IEnumerable<TriggerDef>? triggers = null)
    {
        _tiles = tiles;
        MapVersion = mapVersion;
        Regions = regions is null ? [] : [.. regions];
        Variables = variables is null ? [] : [.. variables];
        Triggers = triggers is null ? [] : [.. triggers];
    }

    public ushort[,] Tiles => _tiles;

    public int Width => _tiles.GetLength(0);

    public int Height => _tiles.GetLength(1);

    public Version MapVersion { get; set; }

    /// <summary>
    /// The TOML table this map was loaded from. Saving updates the fields the editor understands
    /// and keeps unknown fields, including fields inside the trigger layer, from the original file.
    /// </summary>
    public TomlTable? SourceDocument { get; internal set; }

    internal MapSourceInfo? SourceInfo { get; set; }

    public List<TilesetDocument> Tilesets { get; } = [];

    /// <summary>Named areas in world units (one tile is 32 units), used by trigger actions.</summary>
    public List<RegionDef> Regions { get; }

    /// <summary>Trigger variables, each with its initial value.</summary>
    public List<VariableDef> Variables { get; }

    /// <summary>Triggers evaluated by the game's trigger runtime.</summary>
    public List<TriggerDef> Triggers { get; }

    internal bool HasHiddenTriggerEvents(TriggerDef trigger)
    {
        if (SourceInfo is not { } info || !info.TriggerDetails.TryGetValue(trigger, out var details))
        {
            return false;
        }

        foreach (var entry in details.Events)
        {
            if (entry.Known is null)
            {
                return true;
            }
        }

        return false;
    }

    public string? FilePath { get; set; }

    public bool IsDirty { get; set; }

    public ushort Get(int x, int y) => IsInside(x, y) ? _tiles[x, y] : (ushort)0;

    public bool IsInside(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;

    /// <summary>Writes a gid and flags the document dirty when the value actually changed.</summary>
    public bool Set(int x, int y, ushort gid)
    {
        if (!IsInside(x, y) || _tiles[x, y] == gid)
        {
            return false;
        }

        _tiles[x, y] = gid;
        IsDirty = true;
        return true;
    }

    public TilesetDocument? Resolve(ushort gid)
    {
        if (gid == 0)
        {
            return null;
        }

        foreach (var tileset in Tilesets)
        {
            if (tileset.Contains(gid))
            {
                return tileset;
            }
        }

        return null;
    }

    public TilesetDocument? FindTileset(string id)
        => Tilesets.FirstOrDefault(tileset => string.Equals(tileset.Id, id, StringComparison.Ordinal));

    public ushort NextFreeGid()
    {
        var gid = 1;
        foreach (var tileset in Tilesets)
        {
            gid = Math.Max(gid, tileset.GidEnd);
        }

        return (ushort)gid;
    }

    public static MapDocument CreateEmpty(int width, int height)
        => new(new ushort[width, height], new Version(1, 0, 0));

    /// <summary>
    /// Flood fills the connected region of equal gids around (x, y). Returns true when a tile changed.
    /// </summary>
    public bool FloodFill(int x, int y, ushort gid)
    {
        if (!IsInside(x, y))
        {
            return false;
        }

        var target = _tiles[x, y];
        if (target == gid)
        {
            return false;
        }

        var pending = new Stack<(int X, int Y)>();
        pending.Push((x, y));
        var changed = false;

        while (pending.Count > 0)
        {
            var (px, py) = pending.Pop();
            if (!IsInside(px, py) || _tiles[px, py] != target)
            {
                continue;
            }

            _tiles[px, py] = gid;
            IsDirty = true;
            changed = true;

            pending.Push((px + 1, py));
            pending.Push((px - 1, py));
            pending.Push((px, py + 1));
            pending.Push((px, py - 1));
        }

        return changed;
    }
}
