using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using EdgeOfPlain.Core.Definitions.Worlds;
using EdgeOfPlain.MapEditor.Models;
using Tomlyn;
using Tomlyn.Model;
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
        TomlTable? source;
        try
        {
            map = TomlSerializer.Deserialize<Map>(text, _options);
            source = TomlSerializer.Deserialize<TomlTable>(text, _options);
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

        var document = new MapDocument((ushort[,])tiles, map.MapVersion)
        {
            FilePath = fullPath,
            SourceDocument = source,
        };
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

        var text = Serialize(document, map);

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
    /// Serializes the map. When the document came from an existing file, only the fields the
    /// editor owns — version, tile grid, size and tilesets — are copied into that file's parsed
    /// table, so unfamiliar entries such as a trigger layer survive untouched.
    /// </summary>
    private static string Serialize(MapDocument document, Map map)
    {
        var known = TomlSerializer.Deserialize<TomlTable>(TomlSerializer.Serialize(map, _options), _options)
                    ?? new TomlTable();
        known["width"] = (long)document.Width;
        known["height"] = (long)document.Height;

        var source = document.SourceDocument;
        if (source is null)
        {
            return TomlSerializer.Serialize(known, _options);
        }

        // A map loaded without a resolvable content root keeps its tilesets only in the file:
        // the editor could not list them, so it must not blank them out on save.
        var keepSourceTilesets = document.Tilesets.Count == 0 && source.ContainsKey("tilesets");

        foreach (var pair in known)
        {
            if (keepSourceTilesets && pair.Key == "tilesets")
            {
                continue;
            }

            source[pair.Key] = pair.Value;
        }

        return TomlSerializer.Serialize(source, _options);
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
