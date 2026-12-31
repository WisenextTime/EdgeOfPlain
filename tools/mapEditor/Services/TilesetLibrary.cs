using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Models;
using Zio;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Resolves <c>tileset</c> definitions through the game's content store (base content and mods alike)
/// and decodes their textures from the virtual file system, including texture atlases.
/// </summary>
public static class TilesetLibrary
{
    /// <summary>
    /// Loads a tileset by the reference stored on a map entry (a local id or a <c>mod:type/id</c>
    /// reference). The reference becomes the document id, so saving keeps it resolvable.
    /// </summary>
    public static TilesetDocument Load(EditorSession session, string reference, bool loadImage = true)
    {
        var definition = session.Content.Store.Get<TilesetDef>(reference)
                         ?? throw new InvalidOperationException($"Tileset '{reference}' is not registered.");

        var tileData = new Dictionary<int, TileDataInfo>();
        foreach (var (key, value) in definition.TileData)
        {
            if (!int.TryParse(key, out var localId))
            {
                continue;
            }

            tileData[localId] = new TileDataInfo
            {
                Terrain = value.Terrain,
                Renderer = value.Renderer,
                Group = value.Group,
                Random = value.Random,
                Animation = value.Animation,
                AutoTile = value.AutoTile,
            };
        }

        Bitmap? image = null;
        var offsetX = 0;
        var offsetY = 0;

        if (loadImage && !string.IsNullOrWhiteSpace(definition.Texture))
        {
            try
            {
                (image, offsetX, offsetY, _, _) = LoadTexture(session, definition.ResolveResourcePath(definition.Texture));
            }
            catch (Exception)
            {
                // A broken texture should not stop the map from opening; cells render as missing tiles.
                image = null;
                offsetX = 0;
                offsetY = 0;
            }
        }

        return new TilesetDocument
        {
            Id = reference,
            FirstGid = 1,
            TexturePath = definition.Texture,
            Image = image,
            ImageOffsetX = offsetX,
            ImageOffsetY = offsetY,
            ImageWidth = definition.Width,
            ImageHeight = definition.Height,
            TileWidth = definition.TileWidth > 0 ? definition.TileWidth : 32,
            TileHeight = definition.TileHeight > 0 ? definition.TileHeight : 32,
            LeftMargin = Math.Max(0, definition.LeftMargin),
            TopMargin = Math.Max(0, definition.TopMargin),
            RightMargin = Math.Max(0, definition.RightMargin),
            BottomMargin = Math.Max(0, definition.BottomMargin),
            HorizontalSpacing = Math.Max(0, definition.HorizontalSpacing),
            VerticalSpacing = Math.Max(0, definition.VerticalSpacing),
            TileData = tileData,
            PaletteTiles = definition.PaletteTiles,
            Transitions = definition.Transitions,
            Compiled = TryCompile(1, definition),
        };
    }

    private static MapTileset? TryCompile(ushort firstGid, TilesetDef definition)
    {
        try
        {
            return new MapTileset(firstGid, definition);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Every loaded tileset as a unique map reference: the plain id when it resolves unambiguously,
    /// otherwise the fully qualified <c>mod:type/id</c>.
    /// </summary>
    public static IReadOnlyList<string> ListIds(EditorSession session)
    {
        var definitions = session.Content.Store.All<TilesetDef>()
            .OrderBy(definition => definition.FullId, StringComparer.Ordinal)
            .ToList();
        var counts = definitions
            .GroupBy(definition => definition.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        return definitions
            .Select(definition => counts[definition.Id] == 1 ? definition.Id : definition.FullId)
            .ToList();
    }

    internal static (Bitmap Image, int OffsetX, int OffsetY, int Width, int Height) LoadTexture(
        EditorSession session,
        UPath texturePath)
    {
        var fullName = texturePath.FullName;
        var hash = fullName.IndexOf('#');
        var path = hash >= 0 ? fullName[..hash] : fullName;
        var spriteId = hash >= 0 ? fullName[(hash + 1)..] : "main";
        if (string.IsNullOrEmpty(spriteId))
        {
            spriteId = "main";
        }

        var keyBase = WithoutPngExtension(path);
        var atlasPath = keyBase + ".atlas";

        var files = session.Files;
        if (files.FileExists(new UPath(atlasPath)))
        {
            var atlas = session.Engine.Assets.Load<TextureAtlas>(new UPath(atlasPath));
            var sprite = atlas.Sprites
                .FirstOrDefault(candidate => string.Equals(candidate.Id, spriteId, StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrEmpty(sprite.Id))
            {
                throw new InvalidDataException($"Sprite '{spriteId}' was not found in atlas '{atlasPath}'.");
            }

            var pagePath = ResolvePagePath(session, atlas, keyBase, sprite.Page);
            var image = DecodeBitmap(session, pagePath);

            if (sprite.X < 0 || sprite.Y < 0 ||
                sprite.X + sprite.Width > image.PixelSize.Width ||
                sprite.Y + sprite.Height > image.PixelSize.Height)
            {
                image.Dispose();
                throw new InvalidDataException(
                    $"Sprite '{spriteId}' lies outside its page '{pagePath}' in atlas '{atlasPath}'.");
            }

            return (image, sprite.X, sprite.Y, sprite.Width, sprite.Height);
        }

        var pngPath = keyBase + ".png";
        if (files.FileExists(new UPath(pngPath)))
        {
            var image = DecodeBitmap(session, new UPath(pngPath));
            return (image, 0, 0, image.PixelSize.Width, image.PixelSize.Height);
        }

        throw new FileNotFoundException($"Texture '{texturePath}' was not found.");
    }

    private static UPath ResolvePagePath(EditorSession session, TextureAtlas atlas, string atlasKeyBase, int pageIndex)
    {
        string candidate;

        if (atlas.Pages.Count == 0)
        {
            candidate = atlasKeyBase + ".png";
        }
        else
        {
            if (pageIndex < 0 || pageIndex >= atlas.Pages.Count)
            {
                throw new InvalidDataException(
                    $"Atlas '{atlasKeyBase}.atlas' sprite refers to page {pageIndex}, which does not exist.");
            }

            var page = atlas.Pages[pageIndex].Replace('\\', '/').Trim();
            if (page.StartsWith('/'))
            {
                candidate = page;
            }
            else
            {
                var slash = atlasKeyBase.LastIndexOf('/');
                candidate = slash >= 0 ? atlasKeyBase[..(slash + 1)] + page : page;
            }
        }

        var files = session.Files;
        var path = new UPath(candidate);
        if (files.FileExists(path))
        {
            return path;
        }

        if (!Path.HasExtension(path.FullName))
        {
            var withExtension = new UPath(path.FullName + ".png");
            if (files.FileExists(withExtension))
            {
                return withExtension;
            }
        }

        return path;
    }

    private static Bitmap DecodeBitmap(EditorSession session, UPath path)
    {
        using var source = session.Files.OpenReadShared(path);
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        buffer.Position = 0;
        return new Bitmap(buffer);
    }

    private static string WithoutPngExtension(string path)
        => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? path[..^4] : path;
}
