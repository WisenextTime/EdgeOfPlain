using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Models;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>Reads and writes <c>.json</c> (JSONC) maps in the exact format the game serializes.</summary>
public static class MapFileService
{
    private static readonly string[] _triggerKeys = ["regions", "variables", "triggers"];

    private static readonly JsonDocumentOptions _documentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static MapDocument Load(EditorSession session, string mapPath, bool loadTextures = true)
    {
        var options = session.Content.Schema.Options;
        var fullPath = Path.GetFullPath(mapPath);
        var text = File.ReadAllText(fullPath);

        Map map;
        JsonObject source;
        var regions = new List<RegionDef>();
        var variables = new List<VariableDef>();
        var triggers = new List<TriggerDef>();
        var sourceInfo = new MapSourceInfo();

        try
        {
            source = JsonNode.Parse(text, nodeOptions: new JsonNodeOptions { PropertyNameCaseInsensitive = true }, _documentOptions) as JsonObject
                     ?? throw new InvalidDataException("The map contains no JSON object.");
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

        var text = Serialize(document, map, session.Content.Schema.Options, session.Content.Schema.IndentedOptions);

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

    private static Map DeserializeBaseMap(JsonObject source, JsonSerializerOptions options)
    {
        var baseObject = CloneObject(source);
        foreach (var key in _triggerKeys)
        {
            baseObject.Remove(key);
        }

        return baseObject.Deserialize<Map>(options);
    }

    private static void LoadEntries<T>(
        JsonObject source,
        string key,
        List<T> target,
        List<MapSourceEntry> sourceEntries,
        JsonSerializerOptions options) where T : class
    {
        foreach (var raw in ReadObjects(source, key))
        {
            var value = DeserializeEntry<T>(raw, options);
            target.Add(value);
            sourceEntries.Add(new MapSourceEntry(raw, value));
        }
    }

    private static void LoadTriggers(
        EditorSession session,
        JsonObject source,
        List<TriggerDef> target,
        MapSourceInfo sourceInfo,
        JsonSerializerOptions options)
    {
        var knownTypes = KnownTriggerTypes(session);

        foreach (var raw in ReadObjects(source, "triggers"))
        {
            var rawEvents = ReadObjects(raw, "events");
            var rawConditions = ReadObjects(raw, "conditions");
            var rawActions = ReadObjects(raw, "actions");

            var filtered = CloneObject(raw);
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
        JsonObject filtered,
        string key,
        IReadOnlyList<JsonObject> rawEntries,
        HashSet<string> knownTypes)
    {
        if (!filtered.ContainsKey(key))
        {
            return;
        }

        var entries = new JsonArray();
        foreach (var entry in rawEntries)
        {
            if (!IsUnknownType(entry, knownTypes))
            {
                entries.Add(entry.DeepClone());
            }
        }

        filtered[key] = entries;
    }

    private static void BindEntries<T>(
        List<MapSourceEntry> target,
        IReadOnlyList<JsonObject> rawEntries,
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
            if (!string.IsNullOrEmpty(entry.Discriminator))
            {
                result.Add(entry.Discriminator);
            }
        }

        return result;
    }

    private static bool IsUnknownType(JsonObject entry, HashSet<string> knownTypes)
        => entry.TryGetPropertyValue("type", out var typeNode) &&
           typeNode is JsonValue val &&
           val.TryGetValue<string>(out var name) &&
           !knownTypes.Contains(name);

    private static T DeserializeEntry<T>(JsonObject raw, JsonSerializerOptions options) where T : class
        => raw.Deserialize<T>(options)
           ?? throw new InvalidDataException($"The map contains an empty {typeof(T).Name} entry.");

    private static IReadOnlyList<JsonObject> ReadObjects(JsonObject source, string key)
    {
        if (!source.TryGetPropertyValue(key, out var value) || value is null)
        {
            return [];
        }

        if (value is not JsonArray array)
        {
            throw new InvalidDataException($"'{key}' must be an array of objects.");
        }

        var result = new List<JsonObject>(array.Count);
        foreach (var entry in array)
        {
            if (entry is not JsonObject entryObject)
            {
                throw new InvalidDataException($"'{key}' must be an array of objects.");
            }

            result.Add(entryObject);
        }

        return result;
    }

    /// <summary>
    /// Serializes the map. When the document came from an existing file, only known fields are
    /// updated; unknown fields at every level of the trigger layer are kept from the original file.
    /// </summary>
    private static string Serialize(
        MapDocument document,
        Map map,
        JsonSerializerOptions options,
        JsonSerializerOptions indentedOptions)
    {
        var source = document.SourceDocument;
        if (source is null)
        {
            var known = ToObject(map, typeof(Map), options);
            known["width"] = document.Width;
            known["height"] = document.Height;
            RemoveEmptyTriggerKeys(known);
            return known.ToJsonString(indentedOptions);
        }

        var baseMap = map;
        baseMap.Regions = [];
        baseMap.Variables = [];
        baseMap.Triggers = [];
        var baseKnown = ToObject(baseMap, typeof(Map), options);
        foreach (var key in _triggerKeys)
        {
            baseKnown.Remove(key);
        }

        baseKnown["width"] = document.Width;
        baseKnown["height"] = document.Height;

        // A map loaded without a resolvable content root keeps its tilesets only in the file:
        // the editor could not list them, so it must not blank them out on save.
        var keepSourceTilesets = document.Tilesets.Count == 0 && source.ContainsKey("tilesets");

        foreach (var pair in baseKnown)
        {
            if (keepSourceTilesets && pair.Key == "tilesets")
            {
                continue;
            }

            source[pair.Key] = pair.Value?.DeepClone();
        }

        var info = document.SourceInfo;
        SetList(source, "regions",
            BuildObjectArray(info?.Regions, document.Regions, def => ToObject(def, typeof(RegionDef), options)));
        SetList(source, "variables",
            BuildObjectArray(info?.Variables, document.Variables, def => ToObject(def, typeof(VariableDef), options)));
        SetList(source, "triggers",
            BuildObjectArray(info?.Triggers, document.Triggers, trigger => BuildTriggerObject(trigger, info, options)));

        return source.ToJsonString(indentedOptions);
    }

    private static JsonObject BuildTriggerObject(TriggerDef trigger, MapSourceInfo? info, JsonSerializerOptions options)
    {
        var known = ToObject(trigger, typeof(TriggerDef), options);
        if (info is null || !info.TriggerDetails.TryGetValue(trigger, out var details))
        {
            return known;
        }

        var merged = MergeObjects(details.Raw, known);
        merged["events"] = BuildObjectArray(details.Events, trigger.Events,
            def => ToObject(def, typeof(TriggerEventDef), options));
        merged["conditions"] = BuildObjectArray(details.Conditions, trigger.Conditions,
            def => ToObject(def, typeof(TriggerConditionDef), options));
        merged["actions"] = BuildObjectArray(details.Actions, trigger.Actions,
            def => ToObject(def, typeof(TriggerActionDef), options));
        return merged;
    }

    private static JsonArray BuildObjectArray<T>(
        IReadOnlyList<MapSourceEntry>? sourceEntries,
        IReadOnlyList<T> current,
        Func<T, JsonObject> serialize) where T : class
    {
        var result = new JsonArray();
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
                        result.Add(entry.Raw.DeepClone());
                        continue;
                    case T known:
                        if (!alive.Contains(known) || !emitted.Add(known))
                        {
                            continue;
                        }

                        result.Add(MergeObjects(entry.Raw, serialize(known)));
                        continue;
                    default:
                        result.Add(entry.Raw.DeepClone());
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

    private static JsonObject MergeObjects(JsonObject raw, JsonObject known)
    {
        if (TryGetString(raw, "type", out var rawType) &&
            TryGetString(known, "type", out var knownType) &&
            !string.Equals(rawType, knownType, StringComparison.Ordinal))
        {
            return known;
        }

        var merged = CloneObject(raw);
        foreach (var pair in known)
        {
            if (pair.Value is JsonObject knownObject &&
                merged.TryGetPropertyValue(pair.Key, out var existing) &&
                existing is JsonObject rawObject)
            {
                merged[pair.Key] = MergeObjects(rawObject, knownObject);
            }
            else
            {
                merged[pair.Key] = pair.Value?.DeepClone();
            }
        }

        return merged;
    }

    private static bool TryGetString(JsonObject obj, string key, out string? value)
    {
        if (obj.TryGetPropertyValue(key, out var node) && node is JsonValue val && val.TryGetValue<string>(out var str))
        {
            value = str;
            return true;
        }

        value = null;
        return false;
    }

    private static JsonObject ToObject(object value, Type type, JsonSerializerOptions options)
        => JsonSerializer.SerializeToNode(value, type, options) as JsonObject
           ?? throw new InvalidDataException($"Could not serialize {type.Name}.");

    private static JsonObject CloneObject(JsonObject source)
        => source.DeepClone().AsObject();

    private static void SetList(JsonObject source, string key, JsonArray entries)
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

    private static void RemoveEmptyTriggerKeys(JsonObject obj)
    {
        foreach (var key in _triggerKeys)
        {
            if (obj.TryGetPropertyValue(key, out var value) && value is JsonArray { Count: 0 })
            {
                obj.Remove(key);
            }
        }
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
