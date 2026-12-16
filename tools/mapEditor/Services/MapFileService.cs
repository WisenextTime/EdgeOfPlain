using System;
using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.Core.Utils;
using EdgeOfPlain.MapEditor.Models;
using Tomlyn;
using Tomlyn.Model;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>Reads and writes <c>.toml</c> maps in the exact format the game serializes.</summary>
public static class MapFileService
{
    private static readonly string[] _triggerKeys = ["regions", "variables", "triggers"];

    // The game's serializer options, which include the polymorphic map schema mappings
    // (region shapes, trigger events/conditions/actions) once the content pipeline is up.
    private static TomlSerializerOptions Options => TomlynUtils.Options;

    public static MapDocument Load(string mapPath, bool loadTextures = true)
    {
        var fullPath = Path.GetFullPath(mapPath);
        var text = File.ReadAllText(fullPath);

        Map map;
        TomlTable? source;
        try
        {
            map = TomlSerializer.Deserialize<Map>(text, Options);
            source = TomlSerializer.Deserialize<TomlTable>(text, Options);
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

        var document = new MapDocument(tiles, map.MapVersion, map.Regions, map.Variables, map.Triggers)
        {
            FilePath = fullPath,
            SourceDocument = source,
        };

        foreach (var entry in map.Tilesets)
        {
            if (string.IsNullOrWhiteSpace(entry.TileSet))
            {
                continue;
            }

            try
            {
                var tileset = TilesetLibrary.Load(entry.TileSet, loadTextures);
                document.Tilesets.Add(TilesetDocument.WithFirstGid(tileset, entry.FirstGid));
            }
            catch (Exception)
            {
                // The tileset comes from a mod that is missing or broken. Keep the map entry so a save
                // does not drop it; its cells simply render as missing tiles.
                document.Tilesets.Add(new TilesetDocument { Id = entry.TileSet, FirstGid = entry.FirstGid });
            }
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

        map.Regions.AddRange(document.Regions);
        map.Variables.AddRange(document.Variables);
        map.Triggers.AddRange(document.Triggers);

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
        var known = TomlSerializer.Deserialize<TomlTable>(TomlSerializer.Serialize(map, Options), Options)
                    ?? new TomlTable();
        known["width"] = (long)document.Width;
        known["height"] = (long)document.Height;

        // Empty lists would otherwise be written as `triggers = []` and similar lines into every map.
        foreach (var key in _triggerKeys)
        {
            if (known.TryGetValue(key, out var value) && value is TomlArray { Count: 0 })
            {
                known.Remove(key);
            }
        }

        var source = document.SourceDocument;
        if (source is null)
        {
            return TomlSerializer.Serialize(known, Options);
        }

        // A map loaded without a resolvable content root keeps its tilesets only in the file:
        // the editor could not list them, so it must not blank them out on save.
        var keepSourceTilesets = document.Tilesets.Count == 0 && source.ContainsKey("tilesets");

        // The editor owns the trigger layer now: deleting every trigger/variable/region removes the
        // corresponding entry from the source file instead of silently resurrecting it on save.
        foreach (var key in _triggerKeys)
        {
            if (!known.ContainsKey(key))
            {
                source.Remove(key);
            }
        }

        foreach (var pair in known)
        {
            if (keepSourceTilesets && pair.Key == "tilesets")
            {
                continue;
            }

            source[pair.Key] = pair.Value;
        }

        return TomlSerializer.Serialize(source, Options);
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
