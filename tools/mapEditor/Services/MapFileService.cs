using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using EdgeOfPlain.Core.Definitions.Worlds;
using EdgeOfPlain.MapEditor.Models;
using Tomlyn;
using Tomlyn.Serialization;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>Reads and writes <c>.toml</c> maps in the exact format the game serializes.</summary>
public static class MapFileService
{
    private static readonly TomlSerializerOptions _options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static MapDocument Load(string mapPath, bool loadTextures = true)
    {
        var fullPath = Path.GetFullPath(mapPath);
        var text = File.ReadAllText(fullPath);

        Map map;
        try
        {
            map = TomlSerializer.Deserialize<Map>(text, _options);
        }
        catch (Exception exception)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(fullPath)}' is not a readable map file: {exception.Message}", exception);
        }

        var tiles = map.Tiles;
        if (tiles is null || tiles.GetLength(0) <= 0 || tiles.GetLength(1) <= 0)
        {
            throw new InvalidDataException($"'{Path.GetFileName(fullPath)}' contains an empty tile grid.");
        }

        var document = new MapDocument((ushort[,])tiles, map.MapVersion) { FilePath = fullPath };
        var contentRoot = FindContentRoot(fullPath);

        foreach (var entry in map.Tilesets)
        {
            if (string.IsNullOrWhiteSpace(entry.TileSet))
            {
                continue;
            }

            if (contentRoot is null)
            {
                // A map that lives outside a content root still loads: its tiles stay readable, the
                // tilesets simply cannot be resolved and their cells render as missing tiles.
                break;
            }

            var tileset = TilesetLibrary.Load(contentRoot, entry.TileSet, loadTextures);
            document.Tilesets.Add(TilesetDocument.WithFirstGid(tileset, entry.FirstGid));
        }

        return document;
    }

    public static void Save(MapDocument document, string path)
    {
        var fullPath = Path.GetFullPath(path);
        var map = new Map(0, 0) { Tiles = document.Tiles, MapVersion = document.MapVersion };

        foreach (var tileset in document.Tilesets)
        {
            map.Tilesets.Add(new TileSetData { TileSet = tileset.Id, FirstGid = tileset.FirstGid });
        }

        var text = TomlSerializer.Serialize(map, _options);

        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(fullPath, text);
        document.FilePath = fullPath;
        document.IsDirty = false;
    }

    /// <summary>
    /// Finds the content root that owns a map: the closest ancestor holding
    /// <c>Contents/Tilesets</c> or a <c>Textures</c> folder (that is, <c>res/</c> in this repository).
    /// </summary>
    public static string? FindContentRoot(string mapPath)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(mapPath))!);

        for (var depth = 0; depth < 8 && directory is not null; depth++, directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "Contents", "Tilesets")) ||
                Directory.Exists(Path.Combine(directory.FullName, "Textures")))
            {
                return directory.FullName;
            }
        }

        return null;
    }

    /// <summary>Best-effort lookup of the repository content root next to the editor binary.</summary>
    public static string? LocateRepositoryContentRoot()
    {
        var starts = new List<string> { AppContext.BaseDirectory, Directory.GetCurrentDirectory() };

        foreach (var start in starts)
        {
            var directory = new DirectoryInfo(start);

            for (var depth = 0; depth < 10 && directory is not null; depth++, directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, "res");
                if (Directory.Exists(Path.Combine(candidate, "Contents", "Tilesets")))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
