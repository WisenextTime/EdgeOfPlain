using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Media.Imaging;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Resources;
using Zio;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>Loads, discovers references for, and saves <see cref="TilesetDef"/> JSON files.</summary>
public static class TilesetFileService
{
    public static IReadOnlyList<string> DiscoverTextures(EditorSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var results = new HashSet<string>(StringComparer.Ordinal);
        var files = session.Files;
        var assetsRoot = FileMountTable.Assets;
        if (!files.DirectoryExists(assetsRoot))
        {
            return [];
        }

        foreach (var nsDir in files.EnumerateDirectories(assetsRoot, "*", SearchOption.TopDirectoryOnly)
                     .OrderBy(p => p.FullName, StringComparer.Ordinal))
        {
            var ns = nsDir.GetName();
            var texturesDir = nsDir / "Textures";
            if (!files.DirectoryExists(texturesDir))
            {
                continue;
            }

            var usedPngs = new HashSet<UPath>(UPathComparer.OrdinalIgnoreCase);
            var atlasFiles = files.EnumerateFiles(texturesDir, "*.atlas", SearchOption.AllDirectories)
                .OrderBy(p => p.FullName, StringComparer.Ordinal)
                .ToList();

            foreach (var atlasPath in atlasFiles)
            {
                try
                {
                    var atlas = session.Engine.Assets.Load<TextureAtlas>(atlasPath);
                    var relNoExt = WithoutExtension(RelativeFrom(nsDir, atlasPath));
                    var prefix = string.Equals(ns, "base", StringComparison.OrdinalIgnoreCase)
                        ? string.Empty
                        : $"/assets/{ns}/";

                    foreach (var sprite in atlas.Sprites)
                    {
                        if (!string.IsNullOrWhiteSpace(sprite.Id))
                        {
                            results.Add($"{prefix}{relNoExt}#{sprite.Id}");
                        }
                    }

                    if (atlas.Pages.Count == 0)
                    {
                        usedPngs.Add(new UPath(WithoutExtension(atlasPath.FullName) + ".png"));
                    }
                    else
                    {
                        var dir = atlasPath.GetDirectory();
                        foreach (var page in atlas.Pages)
                        {
                            if (string.IsNullOrWhiteSpace(page)) continue;
                            var normalized = page.Replace('\\', '/').Trim();
                            var pagePath = normalized.StartsWith('/') ? new UPath(normalized) : dir / normalized;
                            if (!Path.HasExtension(pagePath.FullName))
                            {
                                pagePath = new UPath(pagePath.FullName + ".png");
                            }

                            usedPngs.Add(pagePath);
                        }
                    }
                }
                catch (Exception)
                {
                    // Skip broken atlases so other textures remain discoverable.
                }
            }

            foreach (var pngPath in files.EnumerateFiles(texturesDir, "*.png", SearchOption.AllDirectories)
                         .OrderBy(p => p.FullName, StringComparer.Ordinal))
            {
                if (usedPngs.Contains(pngPath))
                {
                    continue;
                }

                var relNoExt = WithoutExtension(RelativeFrom(nsDir, pngPath));
                var prefix = string.Equals(ns, "base", StringComparison.OrdinalIgnoreCase)
                    ? string.Empty
                    : $"/assets/{ns}/";
                results.Add($"{prefix}{relNoExt}#main");
            }
        }

        return results.OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    public static IReadOnlyList<string> ListTerrainIds(EditorSession session)
        => ListContentIds<TerrainDef>(session);

    public static IReadOnlyList<string> ListTileRendererIds(EditorSession session)
        => ListContentIds<TileRendererDef>(session);

    public static bool TryResolveTexture(
        EditorSession session,
        string textureRef,
        out Bitmap? image,
        out int offsetX,
        out int offsetY,
        out int width,
        out int height,
        string ownerModId = "base")
    {
        image = null;
        offsetX = 0;
        offsetY = 0;
        width = 0;
        height = 0;

        if (string.IsNullOrWhiteSpace(textureRef))
        {
            return false;
        }

        try
        {
            var resolvedPath = textureRef.StartsWith('/')
                ? new UPath(textureRef)
                : new UPath($"/assets/{ownerModId}/{textureRef.TrimStart('/')}");
            (image, offsetX, offsetY, width, height) = TilesetLibrary.LoadTexture(session, resolvedPath);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static TilesetDef LoadFromFile(EditorSession session, string path)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var text = File.ReadAllText(Path.GetFullPath(path));
        var content = ContentSerializer.Deserialize<ContentDef>(text, session.Content.Schema)
                      ?? throw new InvalidDataException($"'{Path.GetFileName(path)}' is empty.");

        if (content is not TilesetDef tileset)
        {
            throw new InvalidDataException($"'{Path.GetFileName(path)}' is not a tileset definition.");
        }

        return tileset;
    }

    public static TilesetDef LoadFromStore(EditorSession session, string reference)
        => LoadFromStore(session, reference, out _);

    public static TilesetDef LoadFromStore(EditorSession session, string reference, out string sourceModId)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);

        var source = session.Content.Store.Get<TilesetDef>(reference)
                     ?? throw new InvalidOperationException($"Tileset '{reference}' is not registered.");
        sourceModId = source.SourceMod.Id;

        var copy = new TilesetDef(source.Id)
        {
            Width = source.Width,
            Height = source.Height,
            Texture = source.Texture,
            TileWidth = source.TileWidth,
            TileHeight = source.TileHeight,
            LeftMargin = source.LeftMargin,
            TopMargin = source.TopMargin,
            RightMargin = source.RightMargin,
            BottomMargin = source.BottomMargin,
            HorizontalSpacing = source.HorizontalSpacing,
            VerticalSpacing = source.VerticalSpacing,
            PaletteTiles = source.PaletteTiles is null ? null : [.. source.PaletteTiles],
            Transitions = [],
            TileData = [],
        };

        foreach (var transition in source.Transitions)
        {
            copy.Transitions.Add(new TileTransitionDef
            {
                SourceGroup = transition.SourceGroup,
                SourceGroups = transition.SourceGroups is null ? null : [.. transition.SourceGroups],
                TargetGroups = [.. transition.TargetGroups],
                BaseTile = transition.BaseTile,
                Priority = transition.Priority,
                Renderer = transition.Renderer,
            });
        }

        foreach (var (key, value) in source.TileData)
        {
            copy.TileData[key] = new TileData
            {
                Terrain = value.Terrain,
                Renderer = value.Renderer,
                Group = value.Group,
                Animation = value.Animation is null ? null : [.. value.Animation],
                Random = value.Random is null ? null : [.. value.Random],
                AutoTile = value.AutoTile is null
                    ? null
                    : new AutoTileDef
                    {
                        Mode = value.AutoTile.Mode,
                        BaseTile = value.AutoTile.BaseTile,
                        ConnectTo = value.AutoTile.ConnectTo is null ? null : [.. value.AutoTile.ConnectTo],
                        ClampToEdge = value.AutoTile.ClampToEdge,
                        InteriorRandom = value.AutoTile.InteriorRandom is null ? null : [.. value.AutoTile.InteriorRandom],
                        TaperBaseTile = value.AutoTile.TaperBaseTile,
                        TaperOnGroups = value.AutoTile.TaperOnGroups is null ? null : [.. value.AutoTile.TaperOnGroups],
                        TaperRenderer = value.AutoTile.TaperRenderer,
                    },
            };
        }

        return copy;
    }

    public static string? TryResolveDiskPath(EditorSession session, TilesetDef def, string sourceModId = "base")
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(def);

        if (string.IsNullOrWhiteSpace(session.ContentOverrideDirectory))
        {
            return null;
        }

        if (!string.Equals(sourceModId, "base", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var tilesetsDir = Path.Combine(session.ContentOverrideDirectory, "Contents", "Tilesets");
        var direct = Path.Combine(tilesetsDir, $"{def.Id}.json");
        if (File.Exists(direct))
        {
            return Path.GetFullPath(direct);
        }

        if (!Directory.Exists(tilesetsDir))
        {
            return null;
        }

        var docOptions = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        foreach (var file in Directory.EnumerateFiles(tilesetsDir, "*.json", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var node = JsonNode.Parse(File.ReadAllText(file), nodeOptions: new JsonNodeOptions { PropertyNameCaseInsensitive = true }, docOptions) as JsonObject;
                if (node is not null &&
                    node.TryGetPropertyValue("type", out var typeNode) &&
                    typeNode is JsonValue typeVal &&
                    typeVal.TryGetValue<string>(out var typeName) &&
                    string.Equals(typeName, "tileset", StringComparison.OrdinalIgnoreCase) &&
                    node.TryGetPropertyValue("id", out var idNode) &&
                    idNode is JsonValue idVal &&
                    idVal.TryGetValue<string>(out var id) &&
                    string.Equals(id, def.Id, StringComparison.Ordinal))
                {
                    return Path.GetFullPath(file);
                }
            }
            catch (Exception)
            {
                // Ignore unreadable files while scanning.
            }
        }

        return null;
    }

    public static void Save(TilesetDef def, string path)
    {
        ArgumentNullException.ThrowIfNull(def);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var text = Serialize(def);

        using var stream = new FileStream(fullPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
        stream.SetLength(0);
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(text);
    }

    public static string Serialize(TilesetDef def)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, IndentCharacter = '\t', IndentSize = 1 }))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "tileset");
            writer.WriteString("id", def.Id);
            writer.WriteNumber("width", def.Width);
            writer.WriteNumber("height", def.Height);
            writer.WriteString("texture", def.Texture);

            if (def.TileWidth != 32)
                writer.WriteNumber("tileWidth", def.TileWidth);
            if (def.TileHeight != 32)
                writer.WriteNumber("tileHeight", def.TileHeight);
            if (def.LeftMargin != 0)
                writer.WriteNumber("leftMargin", def.LeftMargin);
            if (def.TopMargin != 0)
                writer.WriteNumber("topMargin", def.TopMargin);
            if (def.RightMargin != 0)
                writer.WriteNumber("rightMargin", def.RightMargin);
            if (def.BottomMargin != 0)
                writer.WriteNumber("bottomMargin", def.BottomMargin);
            if (def.HorizontalSpacing != 0)
                writer.WriteNumber("horizontalSpacing", def.HorizontalSpacing);
            if (def.VerticalSpacing != 0)
                writer.WriteNumber("verticalSpacing", def.VerticalSpacing);
            if (def.PaletteTiles is { Length: > 0 } paletteTiles)
            {
                writer.WriteStartArray("paletteTiles");
                foreach (var tile in paletteTiles) writer.WriteNumberValue(tile);
                writer.WriteEndArray();
            }

            var orderedEntries = def.TileData
                .Where(pair => HasCustomData(pair.Value))
                .OrderBy(pair => int.TryParse(pair.Key, out var n) ? n : int.MaxValue)
                .ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .ToList();

            if (orderedEntries.Count > 0)
            {
                writer.WriteStartObject("tileData");
                foreach (var (key, data) in orderedEntries)
                {
                    writer.WriteStartObject(key);

                    if (!string.IsNullOrWhiteSpace(data.Terrain) &&
                        !string.Equals(data.Terrain, "ground", StringComparison.Ordinal))
                    {
                        writer.WriteString("terrain", data.Terrain);
                    }

                    if (!string.IsNullOrWhiteSpace(data.Renderer))
                        writer.WriteString("renderer", data.Renderer);

                    if (!string.IsNullOrWhiteSpace(data.Group))
                        writer.WriteString("group", data.Group);

                    if (data.Random is { Length: > 0 } random)
                    {
                        writer.WriteStartArray("random");
                        foreach (var r in random) writer.WriteNumberValue(r);
                        writer.WriteEndArray();
                    }

                    if (data.Animation is { Length: > 0 } animation)
                    {
                        writer.WriteStartArray("animation");
                        foreach (var a in animation) writer.WriteNumberValue(a);
                        writer.WriteEndArray();
                    }

                    if (data.AutoTile is { Mode: not AutoTileMode.None } autoTile)
                    {
                        writer.WriteStartObject("autoTile");
                        writer.WriteString("mode", autoTile.Mode.ToString());
                        writer.WriteNumber("baseTile", autoTile.BaseTile);
                        if (autoTile.ConnectTo is { Length: > 0 } connectTo)
                        {
                            writer.WriteStartArray("connectTo");
                            foreach (var c in connectTo) writer.WriteStringValue(c);
                            writer.WriteEndArray();
                        }

                        if (!autoTile.ClampToEdge)
                            writer.WriteBoolean("clampToEdge", false);

                        if (autoTile.InteriorRandom is { Length: > 0 } interiorRandom)
                        {
                            writer.WriteStartArray("interiorRandom");
                            foreach (var r in interiorRandom) writer.WriteNumberValue(r);
                            writer.WriteEndArray();
                        }

                        if (autoTile.TaperBaseTile >= 0)
                            writer.WriteNumber("taperBaseTile", autoTile.TaperBaseTile);

                        if (autoTile.TaperOnGroups is { Length: > 0 } taperOnGroups)
                        {
                            writer.WriteStartArray("taperOnGroups");
                            foreach (var g in taperOnGroups) writer.WriteStringValue(g);
                            writer.WriteEndArray();
                        }

                        if (!string.IsNullOrWhiteSpace(autoTile.TaperRenderer))
                            writer.WriteString("taperRenderer", autoTile.TaperRenderer);

                        writer.WriteEndObject();
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndObject();
            }

            if (def.Transitions.Count > 0)
            {
                writer.WriteStartArray("transitions");
                foreach (var transition in def.Transitions)
                {
                    writer.WriteStartObject();
                    if (transition.SourceGroups is { Length: > 0 } sourceGroups)
                    {
                        writer.WriteStartArray("sourceGroups");
                        foreach (var s in sourceGroups) writer.WriteStringValue(s);
                        writer.WriteEndArray();
                    }
                    else if (!string.IsNullOrWhiteSpace(transition.SourceGroup))
                    {
                        writer.WriteString("sourceGroup", transition.SourceGroup);
                    }

                    writer.WriteStartArray("targetGroups");
                    foreach (var t in transition.TargetGroups) writer.WriteStringValue(t);
                    writer.WriteEndArray();

                    writer.WriteNumber("baseTile", transition.BaseTile);
                    if (transition.Priority != 0)
                        writer.WriteNumber("priority", transition.Priority);
                    if (!string.IsNullOrWhiteSpace(transition.Renderer))
                        writer.WriteString("renderer", transition.Renderer);

                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static bool HasCustomData(TileData data)
    {
        var hasTerrain = !string.IsNullOrWhiteSpace(data.Terrain) &&
                         !string.Equals(data.Terrain, "ground", StringComparison.Ordinal);
        var hasRenderer = !string.IsNullOrWhiteSpace(data.Renderer);
        var hasGroup = !string.IsNullOrWhiteSpace(data.Group);
        var hasRandom = data.Random is { Length: > 0 };
        var hasAnimation = data.Animation is { Length: > 0 };
        var hasAutoTile = data.AutoTile is { Mode: not AutoTileMode.None };
        return hasTerrain || hasRenderer || hasGroup || hasRandom || hasAnimation || hasAutoTile;
    }

    private static IReadOnlyList<string> ListContentIds<TDef>(EditorSession session) where TDef : ContentDef
    {
        var definitions = session.Content.Store.All<TDef>()
            .OrderBy(definition => definition.FullId, StringComparer.Ordinal)
            .ToList();
        var counts = definitions
            .GroupBy(definition => definition.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        return definitions
            .Select(definition => counts[definition.Id] == 1 ? definition.Id : definition.FullId)
            .ToList();
    }

    private static string RelativeFrom(UPath root, UPath file)
    {
        var rootText = root.FullName.TrimEnd('/') + "/";
        return file.FullName.StartsWith(rootText, StringComparison.OrdinalIgnoreCase)
            ? file.FullName[rootText.Length..]
            : file.FullName.TrimStart('/');
    }

    private static string WithoutExtension(string path)
    {
        var extension = Path.GetExtension(path);
        return string.IsNullOrEmpty(extension) ? path : path[..^extension.Length];
    }
}
