using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Headless smoke test for the map pipeline: <c>EdgeOfPlain.MapEditor --selftest &lt;map.toml&gt;</c>.
/// Loads a map, reports its contents, writes it to a temporary file and loads it again.
/// </summary>
public static class MapSelfTest
{
    public static int Run(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--tools", StringComparison.Ordinal))
        {
            return RunTools();
        }

        var path = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
            ? Path.GetFullPath(args[0])
            : DefaultMapPath();

        if (path is null || !File.Exists(path))
        {
            Console.WriteLine($"selftest: map not found ({path ?? "<no default map>"})");
            return 2;
        }

        Console.WriteLine($"map        : {path}");
        Console.WriteLine($"content    : {MapFileService.FindContentRoot(path) ?? "<none>"}");

        MapDocument document;
        try
        {
            document = MapFileService.Load(path, loadTextures: false);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"load failed: {exception.GetType().Name}: {exception.Message}");
            return 1;
        }

        Console.WriteLine($"size       : {document.Width} x {document.Height} (version {document.MapVersion})");

        foreach (var tileset in document.Tilesets)
        {
            Console.WriteLine(
                $"tileset    : {tileset.Id} firstGid={tileset.FirstGid} grid={tileset.Columns}x{tileset.Rows} " +
                $"tile={tileset.TileWidth}x{tileset.TileHeight} texture={Path.GetFileName(tileset.TexturePath)}");
        }

        var filled = 0;
        var distinct = new SortedSet<ushort>();
        for (var y = 0; y < document.Height; y++)
        for (var x = 0; x < document.Width; x++)
        {
            var gid = document.Tiles[x, y];
            if (gid == 0)
            {
                continue;
            }

            filled++;
            distinct.Add(gid);
        }

        Console.WriteLine($"filled     : {filled}/{document.Width * document.Height} tiles, gids: {string.Join(",", distinct)}");

        var tempPath = Path.Combine(Path.GetDirectoryName(path)!, ".selftest-roundtrip.toml");
        try
        {
            MapFileService.Save(document, tempPath);
            var reloaded = MapFileService.Load(tempPath, loadTextures: false);

            if (reloaded.Width != document.Width || reloaded.Height != document.Height)
            {
                Console.WriteLine($"round-trip: FAILED (size {reloaded.Width}x{reloaded.Height})");
                return 1;
            }

            for (var y = 0; y < document.Height; y++)
            for (var x = 0; x < document.Width; x++)
            {
                if (reloaded.Tiles[x, y] != document.Tiles[x, y])
                {
                    Console.WriteLine($"round-trip: FAILED at ({x},{y})");
                    return 1;
                }
            }

            Console.WriteLine($"round-trip : OK ({new FileInfo(tempPath).Length} bytes)");
            Console.WriteLine("--- saved file ---");
            foreach (var line in File.ReadLines(tempPath).Take(8))
            {
                Console.WriteLine(line.Length > 120 ? line[..120] + "…" : line);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        return 0;
    }

    private static string? DefaultMapPath()
    {
        var root = MapFileService.LocateRepositoryContentRoot();
        return root is null ? null : Path.Combine(root, "Map", "testMap.toml");
    }

    private static int RunTools()
    {
        var document = MapDocument.CreateEmpty(16, 8);
        var failures = 0;

        void Check(string name, int actual, int expected)
        {
            var ok = actual == expected;
            if (!ok)
            {
                failures++;
            }

            Console.WriteLine($"{(ok ? "PASS" : "FAIL"),-4} {name}: {actual} (expected {expected})");
        }

        int Count(ushort gid)
        {
            var total = 0;
            for (var y = 0; y < document.Height; y++)
            for (var x = 0; x < document.Width; x++)
            {
                if (document.Get(x, y) == gid)
                {
                    total++;
                }
            }

            return total;
        }

        void Apply(IEnumerable<IntPoint> tiles, ushort gid)
        {
            foreach (var tile in tiles)
            {
                document.Set(tile.X, tile.Y, gid);
            }
        }

        // Single tile paint.
        document.Set(1, 1, 1);
        Check("single tile", Count(1), 1);

        // Diagonal line, both ends included -> 4 tiles on 0..3.
        Apply(TileGeometry.Shape(new IntPoint(0, 0), new IntPoint(3, 3), MapTool.Line, false), 2);
        Check("diagonal line", Count(2), 4);

        // Rectangle outline 5,1 .. 8,4 -> perimeter of a 4x4 box = 12 tiles.
        Apply(TileGeometry.Shape(new IntPoint(5, 1), new IntPoint(8, 4), MapTool.Rectangle, false), 3);
        Check("rectangle outline", Count(3), 12);

        // Filled rectangle 10,1 .. 12,3 -> 3x3 = 9 tiles.
        Apply(TileGeometry.Shape(new IntPoint(10, 1), new IntPoint(12, 3), MapTool.Rectangle, true), 4);
        Check("filled rectangle", Count(4), 9);

        // A single-cell rectangle still paints exactly one tile.
        Apply(TileGeometry.Shape(new IntPoint(15, 7), new IntPoint(15, 7), MapTool.Rectangle, false), 5);
        Check("single cell rect", Count(5), 1);

        // The 4x4 outline at 5,1..8,4 leaves a closed 2x2 pocket at 6..7, 2..3 that the fill cannot reach:
        // the flood starts in the pit below the diagonal, so every other empty tile is filled.
        var empties = Count(0);
        var filled = document.FloodFill(0, 7, 6) ? Count(6) : 0;
        Check("flood fill", filled, empties - 4);
        Check("flood fill pocket", document.Get(6, 2) + document.Get(7, 2) + document.Get(6, 3) + document.Get(7, 3), 0);

        // Filling again with the same gid is a no-op.
        Check("flood fill no-op", document.FloodFill(0, 7, 6) ? 1 : 0, 0);

        // Erasing a painted tile restores it; only the untouchable pocket stays empty (4 + 1).
        document.Set(0, 0, 0);
        Check("erase", Count(0), 5);

        Console.WriteLine(failures == 0 ? "tools     : OK" : $"tools     : {failures} failure(s)");
        return failures == 0 ? 0 : 1;
    }
}
