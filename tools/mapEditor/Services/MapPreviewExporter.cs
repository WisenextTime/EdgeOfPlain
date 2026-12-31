using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Models;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>A player/team spawn point marker rendered onto exported map preview images.</summary>
public readonly record struct SpawnPointMarker(int Owner, double WorldX, double WorldY);

/// <summary>Renders a map's tile grid and team spawn markers into a PNG preview image.</summary>
public static class MapPreviewExporter
{
    private const double WorldUnitsPerTile = 32.0;

    private static readonly Color _background = Color.Parse("#0D1219");
    private static readonly Color _missingTile = Color.FromArgb(0x99, 0xFF, 0x40, 0x80);
    private static readonly Color _markerStroke = Color.Parse("#0A0E13");

    /// <summary>
    /// Extracts spawn-point markers from <see cref="PlayerSpawnPointActionDef"/> and any mod-defined
    /// trigger action whose content type or class name contains <c>SpawnPoint</c> and exposes a
    /// point-region reference plus an integer owner/team/player property.
    /// </summary>
    public static IReadOnlyList<SpawnPointMarker> ExtractSpawnPoints(MapDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var markers = new List<SpawnPointMarker>();
        var seen = new HashSet<(int Owner, double X, double Y)>();

        foreach (var trigger in document.Triggers)
        {
            foreach (var action in trigger.Actions)
            {
                if (!TryReadSpawnAction(action, out var regionId, out var owner))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(regionId))
                {
                    continue;
                }

                var region = document.Regions.FirstOrDefault(
                    candidate => string.Equals(candidate.Id, regionId, StringComparison.Ordinal));
                if (region is null || !TryGetRegionCenter(region.Shape, out var worldX, out var worldY))
                {
                    continue;
                }

                if (seen.Add((owner, worldX, worldY)))
                {
                    markers.Add(new SpawnPointMarker(owner, worldX, worldY));
                }
            }
        }

        markers.Sort(static (left, right) =>
        {
            var byOwner = left.Owner.CompareTo(right.Owner);
            if (byOwner != 0) return byOwner;

            var byX = left.WorldX.CompareTo(right.WorldX);
            if (byX != 0) return byX;

            return left.WorldY.CompareTo(right.WorldY);
        });

        return markers;
    }

    public static void ExportPng(MapDocument document, string outputPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        var fullPath = Path.GetFullPath(outputPath);
        var maxDimension = Math.Max(1, Math.Max(document.Width, document.Height));
        var tilePx = Math.Clamp(512 / maxDimension, 2, 32);
        var imageWidth = Math.Max(1, document.Width * tilePx);
        var imageHeight = Math.Max(1, document.Height * tilePx);

        using var bitmap = new RenderTargetBitmap(new PixelSize(imageWidth, imageHeight), new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(new SolidColorBrush(_background), new Rect(0, 0, imageWidth, imageHeight));

            var missingBrush = new SolidColorBrush(_missingTile);
            var overlayScratch = new List<ResolvedTileOverlay>();

            string? GetGroupAt(int gx, int gy)
            {
                if (!document.IsInside(gx, gy))
                {
                    return null;
                }

                var cellGid = document.Tiles[gx, gy];
                if (cellGid == 0)
                {
                    return null;
                }

                var cellTileset = document.Resolve(cellGid);
                if (cellTileset is null)
                {
                    return null;
                }

                return cellTileset.Compiled is { } compiled
                    ? compiled.GetGroup(compiled.LocalId(cellGid))
                    : cellTileset.GetTileData(cellTileset.LocalId(cellGid))?.Group;
            }

            bool IsInside(int gx, int gy) => document.IsInside(gx, gy);

            for (var y = 0; y < document.Height; y++)
            {
                for (var x = 0; x < document.Width; x++)
                {
                    var gid = document.Tiles[x, y];
                    if (gid == 0)
                    {
                        continue;
                    }

                    var dest = new Rect(x * tilePx, y * tilePx, tilePx, tilePx);
                    var tileset = document.Resolve(gid);
                    if (tileset?.Image is null)
                    {
                        context.FillRectangle(missingBrush, dest);
                        continue;
                    }

                    var baseLocalId = tileset.LocalId(gid);
                    var localId = tileset.Compiled is { } compiled
                        ? AutoTileResolver.ResolveLocalId(x, y, compiled, baseLocalId, GetGroupAt, IsInside)
                        : baseLocalId;

                    var src = tileset.SourceRect(localId);
                    if (src.Width <= 0 || src.Height <= 0)
                    {
                        context.FillRectangle(missingBrush, dest);
                        continue;
                    }

                    context.DrawImage(
                        tileset.Image,
                        new Rect(src.X, src.Y, src.Width, src.Height),
                        dest);

                    if (tileset.Compiled is { } compiledOverlays)
                    {
                        AutoTileResolver.CollectOverlays(x, y, compiledOverlays, baseLocalId, GetGroupAt, IsInside, overlayScratch);
                        for (var i = 0; i < overlayScratch.Count; i++)
                        {
                            var overlaySrc = tileset.SourceRect(overlayScratch[i].LocalId);
                            if (overlaySrc.Width > 0 && overlaySrc.Height > 0)
                            {
                                context.DrawImage(
                                    tileset.Image,
                                    new Rect(overlaySrc.X, overlaySrc.Y, overlaySrc.Width, overlaySrc.Height),
                                    dest);
                            }
                        }
                    }
                }
            }

            DrawSpawnMarkers(context, document, imageWidth, imageHeight);
        }

        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = new FileStream(fullPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
        stream.SetLength(0);
        bitmap.Save(stream, new PngBitmapEncoderOptions());
    }

    private static void DrawSpawnMarkers(DrawingContext context, MapDocument document, int imageWidth, int imageHeight)
    {
        var markers = ExtractSpawnPoints(document);
        if (markers.Count == 0)
        {
            return;
        }

        var worldWidth = Math.Max(WorldUnitsPerTile, document.Width * WorldUnitsPerTile);
        var worldHeight = Math.Max(WorldUnitsPerTile, document.Height * WorldUnitsPerTile);
        var radius = Math.Clamp(Math.Min(imageWidth, imageHeight) * 0.032, 7, 16);
        var pen = new Pen(new SolidColorBrush(_markerStroke), 2);
        var fontSize = Math.Clamp(radius * 1.15, 8, 16);
        var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);

        foreach (var marker in markers)
        {
            var px = Math.Clamp(marker.WorldX / worldWidth * imageWidth, radius + 1, Math.Max(radius + 1, imageWidth - radius - 1));
            var py = Math.Clamp(marker.WorldY / worldHeight * imageHeight, radius + 1, Math.Max(radius + 1, imageHeight - radius - 1));

            var faction = ColorF.GetFactionColor(marker.Owner);
            var fillColor = Color.FromArgb(255, faction.R, faction.G, faction.B);
            var fillBrush = new SolidColorBrush(fillColor);
            var center = new Point(px, py);

            context.DrawEllipse(fillBrush, pen, center, radius, radius);

            var label = marker.Owner >= 0
                ? (marker.Owner + 1).ToString(CultureInfo.InvariantCulture)
                : "N";
            var luminance = 0.299 * faction.R + 0.587 * faction.G + 0.114 * faction.B;
            var textBrush = luminance > 150 ? Brushes.Black : Brushes.White;
            var formatted = new FormattedText(
                label,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                typeface,
                fontSize,
                textBrush);

            context.DrawText(formatted, new Point(px - formatted.Width / 2, py - formatted.Height / 2));
        }
    }

    private static bool TryReadSpawnAction(TriggerActionDef action, out string regionId, out int owner)
    {
        if (action is PlayerSpawnPointActionDef playerSpawn)
        {
            regionId = playerSpawn.At;
            owner = playerSpawn.Owner;
            return true;
        }

        regionId = string.Empty;
        owner = 0;

        var type = action.GetType();
        var contentTypeName = type.GetCustomAttribute<ContentTypeNameAttribute>()?.Name;
        var isSpawnType =
            (contentTypeName is not null && contentTypeName.Contains("SpawnPoint", StringComparison.OrdinalIgnoreCase)) ||
            type.Name.Contains("SpawnPoint", StringComparison.OrdinalIgnoreCase);

        if (!isSpawnType)
        {
            return false;
        }

        PropertyInfo? regionProperty = null;
        PropertyInfo? ownerProperty = null;

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead)
            {
                continue;
            }

            if (regionProperty is null &&
                property.PropertyType == typeof(string) &&
                property.GetCustomAttribute<MapReferenceAttribute>()?.Kind is MapReferenceKind.PointRegion or MapReferenceKind.Region)
            {
                regionProperty = property;
            }

            if (ownerProperty is null &&
                property.PropertyType == typeof(int) &&
                (property.Name.Equals("Owner", StringComparison.OrdinalIgnoreCase) ||
                 property.Name.Equals("Team", StringComparison.OrdinalIgnoreCase) ||
                 property.Name.Equals("Player", StringComparison.OrdinalIgnoreCase)))
            {
                ownerProperty = property;
            }
        }

        if (regionProperty is null)
        {
            return false;
        }

        regionId = regionProperty.GetValue(action) as string ?? string.Empty;
        owner = ownerProperty?.GetValue(action) is int value ? value : 0;
        return !string.IsNullOrWhiteSpace(regionId);
    }

    private static bool TryGetRegionCenter(RegionShapeDef shape, out double x, out double y)
    {
        switch (shape)
        {
            case PointRegionShapeDef point:
                x = (double)(decimal)point.Position.X;
                y = (double)(decimal)point.Position.Y;
                return true;
            case RectRegionShapeDef rect:
                x = (double)(decimal)(rect.Position.X + rect.Size.X / 2);
                y = (double)(decimal)(rect.Position.Y + rect.Size.Y / 2);
                return true;
            case CircleRegionShapeDef circle:
                x = (double)(decimal)circle.Position.X;
                y = (double)(decimal)circle.Position.Y;
                return true;
            default:
                x = 0;
                y = 0;
                return false;
        }
    }
}
