using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Models;
using Tomlyn;
using Tomlyn.Model;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>Reads and writes <c>.toml</c> maps in the exact format the game serializes.</summary>
public static class MapFileService
{
    private static readonly string[] _triggerKeys = ["regions", "variables", "triggers"];

    public static MapDocument Load(EditorSession session, string mapPath, bool loadTextures = true)
    {
        var options = session.Content.Schema.Options;
        var fullPath = Path.GetFullPath(mapPath);
        var text = File.ReadAllText(fullPath);

        Map map;
        TomlTable source;
        var regions = new List<RegionDef>();
        var variables = new List<VariableDef>();
        var triggers = new List<TriggerDef>();
        var sourceInfo = new MapSourceInfo();

        try
        {
            source = TomlSerializer.Deserialize<TomlTable>(text, options)
                     ?? throw new InvalidDataException("The map contains no TOML table.");
            map = DeserializeBaseMap(source, options);
            LoadEntries(source, "regions", regions, sourceInfo.Regions, options);
            LoadEntries(source, "variables", variables, sourceInfo.Variables, options);
            LoadTriggers(session, source, triggers, sourceInfo, options);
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

        var document = new MapDocument(tiles, map.MapVersion, regions, variables, triggers)
        {
            FilePath = fullPath,
            SourceDocument = source,
            SourceInfo = sourceInfo,
        };

        foreach (var entry in map.Tilesets)
        {
            if (string.IsNullOrWhiteSpace(entry.TileSet))
            {
                continue;
            }

            try
            {
                var tileset = TilesetLibrary.Load(session, entry.TileSet, loadTextures);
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

    public static void Save(EditorSession session, MapDocument document, string path)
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

        var text = Serialize(document, map, session.Content.Schema.Options);

        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using (var stream = new FileStream(fullPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read))
        {
            stream.SetLength(0);
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write(text);
        }
        document.FilePath = fullPath;
        document.IsDirty = false;
    }

    private static Map DeserializeBaseMap(TomlTable source, TomlSerializerOptions options)
    {
        var baseTable = CloneTable(source);
        foreach (var key in _triggerKeys)
        {
            baseTable.Remove(key);
        }

        return TomlSerializer.Deserialize<Map>(TomlSerializer.Serialize(baseTable, options), options);
    }

    private static void LoadEntries<T>(
        TomlTable source,
        string key,
        List<T> target,
        List<MapSourceEntry> sourceEntries,
        TomlSerializerOptions options) where T : class
    {
        foreach (var raw in ReadTables(source, key))
        {
            var value = DeserializeEntry<T>(raw, options);
            target.Add(value);
            sourceEntries.Add(new MapSourceEntry(raw, value));
        }
    }

    private static void LoadTriggers(
        EditorSession session,
        TomlTable source,
        List<TriggerDef> target,
        MapSourceInfo sourceInfo,
        TomlSerializerOptions options)
    {
        var knownTypes = KnownTriggerTypes(session);

        foreach (var raw in ReadTables(source, "triggers"))
        {
            var rawEvents = ReadTables(raw, "events");
            var rawConditions = ReadTables(raw, "conditions");
            var rawActions = ReadTables(raw, "actions");

            var filtered = CloneTable(raw);
            SetFiltered(filtered, "events", rawEvents, knownTypes);
            SetFiltered(filtered, "conditions", rawConditions, knownTypes);
            SetFiltered(filtered, "actions", rawActions, knownTypes);

            var trigger = DeserializeEntry<TriggerDef>(filtered, options);
            target.Add(trigger);
            sourceInfo.Triggers.Add(new MapSourceEntry(raw, trigger));

            var details = new TriggerSourceInfo(raw);
            BindEntries(details.Events, rawEvents, trigger.Events, knownTypes);
            BindEntries(details.Conditions, rawConditions, trigger.Conditions, knownTypes);
            BindEntries(details.Actions, rawActions, trigger.Actions, knownTypes);
            sourceInfo.TriggerDetails.Add(trigger, details);
        }
    }

    private static HashSet<string> KnownTriggerTypes(EditorSession session)
    {
        var result = KnownDiscriminators<RegionShapeDef>(session);
        result.UnionWith(KnownDiscriminators<TriggerEventDef>(session));
        result.UnionWith(KnownDiscriminators<TriggerConditionDef>(session));
        result.UnionWith(KnownDiscriminators<TriggerActionDef>(session));
        return result;
    }

    private static void SetFiltered(
        TomlTable filtered,
        string key,
        IReadOnlyList<TomlTable> rawEntries,
        HashSet<string> knownTypes)
    {
        if (!filtered.ContainsKey(key))
        {
            return;
        }

        var entries = new TomlTableArray();
        foreach (var entry in rawEntries)
        {
            if (!IsUnknownType(entry, knownTypes))
            {
                entries.Add(entry);
            }
        }

        filtered[key] = entries;
    }

    private static void BindEntries<T>(
        List<MapSourceEntry> target,
        IReadOnlyList<TomlTable> rawEntries,
        IReadOnlyList<T> knownValues,
        HashSet<string> knownTypes) where T : class
    {
        var knownIndex = 0;
        foreach (var raw in rawEntries)
        {
            if (IsUnknownType(raw, knownTypes))
            {
                target.Add(new MapSourceEntry(raw, null));
                continue;
            }

            if (knownIndex >= knownValues.Count)
            {
                throw new InvalidDataException("A trigger item disappeared while loading.");
            }

            target.Add(new MapSourceEntry(raw, knownValues[knownIndex++]));
        }

        if (knownIndex != knownValues.Count)
        {
            throw new InvalidDataException("A trigger item appeared while loading.");
        }
    }

    private static HashSet<string> KnownDiscriminators<TBase>(EditorSession session)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in session.Content.Schema.BuildDerivedTypes<TBase>())
        {
            if (entry.Discriminator is not null)
            {
                result.Add(entry.Discriminator!);
            }
        }

        return result;
    }

    private static bool IsUnknownType(TomlTable entry, HashSet<string> knownTypes)
        => entry.TryGetValue("type", out var type) &&
           type is string name &&
           !knownTypes.Contains(name);

    private static T DeserializeEntry<T>(TomlTable raw, TomlSerializerOptions options) where T : class
    {
        var text = TomlSerializer.Serialize(raw, options);
        return TomlSerializer.Deserialize<T>(text, options)
               ?? throw new InvalidDataException($"The map contains an empty {typeof(T).Name} entry.");
    }

    private static IReadOnlyList<TomlTable> ReadTables(TomlTable table, string key)
    {
        if (!table.TryGetValue(key, out var value))
        {
            return [];
        }

        var result = new List<TomlTable>();
        if (value is TomlTableArray tableArray)
        {
            foreach (var entry in tableArray)
            {
                result.Add(entry);
            }

            return result;
        }

        if (value is TomlArray array)
        {
            foreach (var entry in array)
            {
                if (entry is not TomlTable entryTable)
                {
                    throw new InvalidDataException($"'{key}' must be an array of tables.");
                }

                result.Add(entryTable);
            }

            return result;
        }

        throw new InvalidDataException($"'{key}' must be an array of tables.");
    }

    /// <summary>
    /// Serializes the map. When the document came from an existing file, only known fields are
    /// updated; unknown fields at every level of the trigger layer are kept from the original file.
    /// </summary>
    private static string Serialize(MapDocument document, Map map, TomlSerializerOptions options)
    {
        var source = document.SourceDocument;
        if (source is null)
        {
            var known = ToTable(map, typeof(Map), options);
            known["width"] = (long)document.Width;
            known["height"] = (long)document.Height;
            RemoveEmptyTriggerKeys(known);
            return TomlSerializer.Serialize(known, options);
        }

        var baseMap = map;
        baseMap.Regions = [];
        baseMap.Variables = [];
        baseMap.Triggers = [];
        var baseKnown = ToTable(baseMap, typeof(Map), options);
        foreach (var key in _triggerKeys)
        {
            baseKnown.Remove(key);
        }

        baseKnown["width"] = (long)document.Width;
        baseKnown["height"] = (long)document.Height;

        // A map loaded without a resolvable content root keeps its tilesets only in the file:
        // the editor could not list them, so it must not blank them out on save.
        var keepSourceTilesets = document.Tilesets.Count == 0 && source.ContainsKey("tilesets");

        foreach (var pair in baseKnown)
        {
            if (keepSourceTilesets && pair.Key == "tilesets")
            {
                continue;
            }

            source[pair.Key] = pair.Value;
        }

        var info = document.SourceInfo;
        SetList(source, "regions",
            BuildTableArray(info?.Regions, document.Regions, def => ToTable(def, typeof(RegionDef), options)));
        SetList(source, "variables",
            BuildTableArray(info?.Variables, document.Variables, def => ToTable(def, typeof(VariableDef), options)));
        SetList(source, "triggers",
            BuildTableArray(info?.Triggers, document.Triggers, trigger => BuildTriggerTable(trigger, info, options)));

        return TomlSerializer.Serialize(source, options);
    }

    private static TomlTable BuildTriggerTable(TriggerDef trigger, MapSourceInfo? info, TomlSerializerOptions options)
    {
        var known = ToTable(trigger, typeof(TriggerDef), options);
        if (info is null || !info.TriggerDetails.TryGetValue(trigger, out var details))
        {
            return known;
        }

        var merged = MergeTables(details.Raw, known);
        merged["events"] = BuildTableArray(details.Events, trigger.Events,
            def => ToTable(def, typeof(TriggerEventDef), options));
        merged["conditions"] = BuildTableArray(details.Conditions, trigger.Conditions,
            def => ToTable(def, typeof(TriggerConditionDef), options));
        merged["actions"] = BuildTableArray(details.Actions, trigger.Actions,
            def => ToTable(def, typeof(TriggerActionDef), options));
        return merged;
    }

    private static TomlTableArray BuildTableArray<T>(
        IReadOnlyList<MapSourceEntry>? sourceEntries,
        IReadOnlyList<T> current,
        Func<T, TomlTable> serialize) where T : class
    {
        var result = new TomlTableArray();
        var alive = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var item in current)
        {
            alive.Add(item);
        }

        var emitted = new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (sourceEntries is not null)
        {
            foreach (var entry in sourceEntries)
            {
                switch (entry.Known)
                {
                    case null:
                        result.Add(entry.Raw);
                        continue;
                    case T known:
                        if (!alive.Contains(known) || !emitted.Add(known))
                        {
                            continue;
                        }

                        result.Add(MergeTables(entry.Raw, serialize(known)));
                        continue;
                    default:
                        result.Add(entry.Raw);
                        continue;
                }
            }
        }

        foreach (var item in current)
        {
            if (emitted.Add(item))
            {
                result.Add(serialize(item));
            }
        }

        return result;
    }

    private static TomlTable MergeTables(TomlTable raw, TomlTable known)
    {
        if (raw.TryGetValue("type", out var rawType) &&
            known.TryGetValue("type", out var knownType) &&
            !Equals(rawType, knownType))
        {
            return known;
        }

        var merged = CloneTable(raw);
        foreach (var pair in known)
        {
            if (pair.Value is TomlTable knownTable &&
                merged.TryGetValue(pair.Key, out var existing) &&
                existing is TomlTable rawTable)
            {
                merged[pair.Key] = MergeTables(rawTable, knownTable);
            }
            else
            {
                merged[pair.Key] = pair.Value;
            }
        }

        return merged;
    }

    private static TomlTable ToTable(object value, Type type, TomlSerializerOptions options)
    {
        var table = TomlSerializer.Deserialize<TomlTable>(
            TomlSerializer.Serialize(value, type, options), options);
        return table ?? throw new InvalidDataException($"Could not serialize {type.Name}.");
    }

    private static TomlTable CloneTable(TomlTable source)
    {
        var clone = new TomlTable();
        foreach (var pair in source)
        {
            clone[pair.Key] = pair.Value;
        }

        return clone;
    }

    private static void SetList(TomlTable source, string key, TomlTableArray entries)
    {
        if (entries.Count == 0)
        {
            source.Remove(key);
        }
        else
        {
            source[key] = entries;
        }
    }

    private static void RemoveEmptyTriggerKeys(TomlTable table)
    {
        foreach (var key in _triggerKeys)
        {
            if (table.TryGetValue(key, out var value) && IsEmptyArray(value))
            {
                table.Remove(key);
            }
        }
    }

    private static bool IsEmptyArray(object? value)
        => value switch
        {
            TomlArray array => array.Count == 0,
            TomlTableArray tables => tables.Count == 0,
            _ => false
        };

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
                var baseCandidate = Path.Combine(directory.FullName, "res", "base");
                if (Directory.Exists(Path.Combine(baseCandidate, "Contents", "Tilesets")))
                {
                    return baseCandidate;
                }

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
