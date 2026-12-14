using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;
using EdgeOfPlain.MapEditor.Models;
using Tomlyn;
using Tomlyn.Serialization;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Loads <c>tileset</c> definitions straight from a content root (<c>res/Contents/Tilesets/**</c>)
/// without going through the game's mod pipeline.
/// </summary>
public static partial class TilesetLibrary
{
    private static readonly TomlSerializerOptions _options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static TilesetDocument Load(string contentRoot, string id, bool loadImage = true)
    {
        var file = FindTilesetFile(contentRoot, id)
                   ?? throw new FileNotFoundException(
                       $"Tileset '{id}' was not found under '{Path.Combine(contentRoot, "Contents", "Tilesets")}'.");

        var text = File.ReadAllText(file);
        var dto = TomlSerializer.Deserialize<TilesetToml>(text, _options)
                  ?? throw new InvalidDataException($"Tileset file '{file}' is empty.");

        var texturePath = ResolveTexturePath(contentRoot, dto.Texture);
        Bitmap? image = null;

        if (loadImage)
        {
            if (texturePath is null || !File.Exists(texturePath))
            {
                throw new FileNotFoundException(
                    $"Tileset '{id}' references texture '{dto.Texture}', which does not exist at " +
                    $"'{texturePath ?? "<unresolved>"}'.");
            }

            image = new Bitmap(texturePath);
        }

        var tileData = new Dictionary<int, TileDataInfo>();
        foreach (var (key, value) in dto.TileData ?? [])
        {
            if (!int.TryParse(key, out var localId))
            {
                continue;
            }

            tileData[localId] = new TileDataInfo
            {
                Terrain = value.Terrain ?? "ground",
                Renderer = value.Renderer ?? string.Empty,
                Random = value.Random,
                Animation = value.Animation,
            };
        }

        return new TilesetDocument
        {
            Id = dto.Id ?? id,
            FirstGid = 1,
            TexturePath = texturePath ?? dto.Texture ?? string.Empty,
            Image = image,
            ImageWidth = dto.Width,
            ImageHeight = dto.Height,
            TileWidth = dto.TileWidth > 0 ? dto.TileWidth : 32,
            TileHeight = dto.TileHeight > 0 ? dto.TileHeight : 32,
            LeftMargin = Math.Max(0, dto.LeftMargin),
            TopMargin = Math.Max(0, dto.TopMargin),
            RightMargin = Math.Max(0, dto.RightMargin),
            BottomMargin = Math.Max(0, dto.BottomMargin),
            HorizontalSpacing = Math.Max(0, dto.HorizontalSpacing),
            VerticalSpacing = Math.Max(0, dto.VerticalSpacing),
            TileData = tileData,
        };
    }

    /// <summary>Every tileset id declared under the content root, in file order.</summary>
    public static IReadOnlyList<string> ListIds(string contentRoot)
    {
        var directory = Path.Combine(contentRoot, "Contents", "Tilesets");
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var ids = new List<string>();
        foreach (var file in Directory.EnumerateFiles(directory, "*.toml", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (!LooksLikeTileset(text))
            {
                continue;
            }

            var id = IdRegex().Match(text);
            if (id.Success)
            {
                ids.Add(id.Groups[1].Value);
            }
        }

        ids.Sort(StringComparer.Ordinal);
        return ids;
    }

    public static string? FindTilesetFile(string contentRoot, string id)
    {
        var directory = Path.Combine(contentRoot, "Contents", "Tilesets");
        if (!Directory.Exists(directory))
        {
            return null;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*.toml", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (!LooksLikeTileset(text))
            {
                continue;
            }

            if (string.Equals(IdRegex().Match(text).Groups[1].Value, id, StringComparison.Ordinal))
            {
                return file;
            }
        }

        return null;
    }

    private static bool LooksLikeTileset(string text)
        => TypeRegex().Match(text) is { Success: true } type &&
           string.Equals(type.Groups[1].Value, "tileset", StringComparison.Ordinal);

    private static string? ResolveTexturePath(string contentRoot, string? texture)
    {
        if (string.IsNullOrWhiteSpace(texture))
        {
            return null;
        }

        // Region syntax: "Textures/Tiles/testTile#main" -> the whole image is enough for the editor.
        var hash = texture.IndexOf('#');
        var path = (hash >= 0 ? texture[..hash] : texture).Replace('\\', '/').Trim();

        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var fullPath = path.StartsWith('/')
            ? Path.GetFullPath(Path.Combine(contentRoot, path.TrimStart('/')))
            : Path.GetFullPath(Path.Combine(contentRoot, path));

        // Content paths are written without a file extension; probe the formats the game loads.
        if (File.Exists(fullPath) || Path.HasExtension(fullPath))
        {
            return fullPath;
        }

        foreach (var extension in _textureExtensions)
        {
            var candidate = fullPath + extension;
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return fullPath;
    }

    private static readonly string[] _textureExtensions = [".png", ".jpg", ".jpeg", ".webp", ".bmp"];

    [GeneratedRegex(@"^\s*type\s*=\s*""([^""]+)""", RegexOptions.Multiline)]
    private static partial Regex TypeRegex();

    [GeneratedRegex(@"^\s*id\s*=\s*""([^""]+)""", RegexOptions.Multiline)]
    private static partial Regex IdRegex();

    public sealed class TilesetToml
    {
        public string? Type { get; set; }

        public string? Id { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }

        public string? Texture { get; set; }

        public int TileWidth { get; set; } = 32;

        public int TileHeight { get; set; } = 32;

        public int LeftMargin { get; set; }

        public int TopMargin { get; set; }

        public int RightMargin { get; set; }

        public int BottomMargin { get; set; }

        public int HorizontalSpacing { get; set; }

        public int VerticalSpacing { get; set; }

        public Dictionary<string, TileDataToml>? TileData { get; set; }
    }

    public sealed class TileDataToml
    {
        public string? Terrain { get; set; }

        public string? Renderer { get; set; }

        public int[]? Random { get; set; }

        public int[]? Animation { get; set; }
    }
}
