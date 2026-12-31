using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;
using FixedMathSharp;

namespace EdgeOfPlain.MapEditor.Controls;

/// <summary>Reports the tile the pointer is over; <c>Inside</c> is false outside the map bounds.</summary>
public readonly record struct TileHoverEventArgs(int X, int Y, bool Inside);

/// <summary>Reports a new world position for a region being dragged on the canvas.</summary>
public readonly record struct RegionMoveEventArgs(string RegionId, double X, double Y);

/// <summary>Reports the world position where the user clicked to place a new region.</summary>
public readonly record struct RegionPlacementEventArgs(double X, double Y);

/// <summary>Reports the bounding dimensions (in tiles) of an active shape drag preview.</summary>
public readonly record struct ShapePreviewEventArgs(bool Active, int Width, int Height);

/// <summary>
/// The map canvas: draws the tile grid, handles paint/erase/fill/pick/line/rectangle/ellipse
/// and pan/zoom. It owns no state beyond the view camera and the current gesture.
/// </summary>
public sealed class TileCanvas : Control
{
    public const int DefaultChunkSize = 32;
    public const int MinChunkSize = 2;
    public const int MaxChunkSize = 256;
    public const int MinBrushSize = 1;
    public const int MaxBrushSize = 9;
    private const double MinZoom = 3;
    private const double MaxZoom = 128;

    private static readonly IBrush _mapBackground = new SolidColorBrush(Color.Parse("#0D1219"));
    private static readonly IBrush _outsideBackground = new SolidColorBrush(Color.Parse("#0A0E13"));
    private static readonly IPen _mapBorderPen = new Pen(new SolidColorBrush(Color.Parse("#2A3442")));
    private static readonly IPen _gridPen = new Pen(new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)));
    private static readonly IPen _gridPenDense = new Pen(new SolidColorBrush(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)));
    private static readonly IPen _chunkPen = new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)));
    private static readonly IPen _hoverPen = new Pen(new SolidColorBrush(Color.Parse("#5CC0FF")), 1.5);
    private static readonly IBrush _brushHoverFill = new SolidColorBrush(Color.FromArgb(0x28, 0x5C, 0xC0, 0xFF));
    private static readonly IBrush _previewFill = new SolidColorBrush(Color.FromArgb(0x55, 0x5C, 0xC0, 0xFF));
    private static readonly IPen _previewPen = new Pen(new SolidColorBrush(Color.FromArgb(0xCC, 0x5C, 0xC0, 0xFF)));
    private static readonly IBrush _missingTileBrush = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0x40, 0x80));
    private static readonly Color[] _regionColors =
    [
        Color.Parse("#5CC0FF"),
        Color.Parse("#FFB454"),
        Color.Parse("#7BD88F"),
        Color.Parse("#C792EA"),
        Color.Parse("#FF7A93"),
        Color.Parse("#4FD6C8"),
    ];

    public static readonly StyledProperty<MapDocument?> DocumentProperty =
        AvaloniaProperty.Register<TileCanvas, MapDocument?>(nameof(Document));

    public static readonly StyledProperty<MapTool> ToolProperty =
        AvaloniaProperty.Register<TileCanvas, MapTool>(nameof(Tool));

    public static readonly StyledProperty<int> SelectedGidProperty =
        AvaloniaProperty.Register<TileCanvas, int>(nameof(SelectedGid));

    public static readonly StyledProperty<bool> ShowGridProperty =
        AvaloniaProperty.Register<TileCanvas, bool>(nameof(ShowGrid), true);

    public static readonly StyledProperty<bool> ShowChunkBordersProperty =
        AvaloniaProperty.Register<TileCanvas, bool>(nameof(ShowChunkBorders), true);

    public static readonly StyledProperty<int> ChunkSizeProperty =
        AvaloniaProperty.Register<TileCanvas, int>(
            nameof(ChunkSize), DefaultChunkSize, coerce: CoerceChunkSize);

    public static readonly StyledProperty<bool> FillShapesProperty =
        AvaloniaProperty.Register<TileCanvas, bool>(nameof(FillShapes));

    public static readonly StyledProperty<int> BrushSizeProperty =
        AvaloniaProperty.Register<TileCanvas, int>(
            nameof(BrushSize), 1, coerce: CoerceBrushSize);

    public static readonly StyledProperty<bool> ShowRegionsProperty =
        AvaloniaProperty.Register<TileCanvas, bool>(nameof(ShowRegions), true);

    public static readonly StyledProperty<string?> SelectedRegionIdProperty =
        AvaloniaProperty.Register<TileCanvas, string?>(nameof(SelectedRegionId), string.Empty);

    /// <summary>Bumped by the editor whenever a region is added, removed or reshaped.</summary>
    public static readonly StyledProperty<int> RegionsVersionProperty =
        AvaloniaProperty.Register<TileCanvas, int>(nameof(RegionsVersion));

    /// <summary>Bumped by the editor whenever tile contents or dimensions change externally (undo/redo/fill/resize).</summary>
    public static readonly StyledProperty<int> TilesVersionProperty =
        AvaloniaProperty.Register<TileCanvas, int>(nameof(TilesVersion));

    /// <summary>While true, left clicks place a new region instead of running the tile tool.</summary>
    public static readonly StyledProperty<bool> IsPlacingRegionProperty =
        AvaloniaProperty.Register<TileCanvas, bool>(nameof(IsPlacingRegion));

    /// <summary>Shape kind drawn as the placement ghost: point, rect or circle.</summary>
    public static readonly StyledProperty<string?> PendingRegionShapeKindProperty =
        AvaloniaProperty.Register<TileCanvas, string?>(nameof(PendingRegionShapeKind), "point");

    /// <summary>Pixels per tile; 32 means 100%.</summary>
    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<TileCanvas, double>(
            nameof(Zoom), 32d, defaultBindingMode: BindingMode.TwoWay, coerce: CoerceZoom);

    static TileCanvas()
    {
        // Without this the canvas only repaints on the next pointer move, so toggling the grid or the
        // chunk borders looked like the editor had frozen until the mouse re-entered the map.
        AffectsRender<TileCanvas>(
            ToolProperty,
            SelectedGidProperty,
            ShowGridProperty,
            ShowChunkBordersProperty,
            ChunkSizeProperty,
            FillShapesProperty,
            BrushSizeProperty,
            ShowRegionsProperty,
            SelectedRegionIdProperty,
            RegionsVersionProperty,
            TilesVersionProperty,
            IsPlacingRegionProperty,
            PendingRegionShapeKindProperty,
            ZoomProperty);
    }

    private Point _origin;
    private bool _needsFit = true;
    private IntPoint? _hover;
    private bool _painting;
    private IntPoint? _strokePrevious;
    private readonly List<TileCellChange> _strokeChanges = [];
    private readonly List<ResolvedTileOverlay> _overlayScratch = [];
    private IntPoint? _shapeStart;
    private IntPoint? _shapeEnd;
    private bool _panning;
    private bool _spaceHeld;
    private bool _skipZoomAnchor;
    private Point _panAnchor;
    private Point _panOrigin;
    private string? _draggingRegionId;
    private Point _regionDragStart;
    private double _regionDragOriginX;
    private double _regionDragOriginY;
    private double _regionDragX;
    private double _regionDragY;
    private bool _regionDragMoved;
    private Point? _pointerPosition;
    private readonly Cursor _defaultCursor = new(StandardCursorType.Cross);
    private readonly Cursor _regionCursor = new(StandardCursorType.SizeAll);
    private readonly Cursor _panCursor = new(StandardCursorType.Hand);

    public TileCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = _defaultCursor;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    public event EventHandler<TileHoverEventArgs>? HoverChanged;

    public event EventHandler? MapEdited;

    public event EventHandler<IReadOnlyList<TileCellChange>>? TileBatchCommitted;

    public event EventHandler<ushort>? GidPicked;

    public event EventHandler<ushort>? GidQuickPicked;

    public event EventHandler<ShapePreviewEventArgs>? ShapePreviewChanged;

    public event EventHandler<string>? RegionSelected;

    public event EventHandler<RegionMoveEventArgs>? RegionMoved;

    public event EventHandler<RegionPlacementEventArgs>? RegionPlaced;

    public event EventHandler? RegionPlacementCancelled;

    public MapDocument? Document
    {
        get => GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    public MapTool Tool
    {
        get => GetValue(ToolProperty);
        set => SetValue(ToolProperty, value);
    }

    public int SelectedGid
    {
        get => GetValue(SelectedGidProperty);
        set => SetValue(SelectedGidProperty, value);
    }

    public bool ShowGrid
    {
        get => GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    public bool ShowChunkBorders
    {
        get => GetValue(ShowChunkBordersProperty);
        set => SetValue(ShowChunkBordersProperty, value);
    }

    public int ChunkSize
    {
        get => GetValue(ChunkSizeProperty);
        set => SetValue(ChunkSizeProperty, value);
    }

    public bool FillShapes
    {
        get => GetValue(FillShapesProperty);
        set => SetValue(FillShapesProperty, value);
    }

    public int BrushSize
    {
        get => GetValue(BrushSizeProperty);
        set => SetValue(BrushSizeProperty, value);
    }

    public bool ShowRegions
    {
        get => GetValue(ShowRegionsProperty);
        set => SetValue(ShowRegionsProperty, value);
    }

    public string? SelectedRegionId
    {
        get => GetValue(SelectedRegionIdProperty);
        set => SetValue(SelectedRegionIdProperty, value);
    }

    public int RegionsVersion
    {
        get => GetValue(RegionsVersionProperty);
        set => SetValue(RegionsVersionProperty, value);
    }

    public int TilesVersion
    {
        get => GetValue(TilesVersionProperty);
        set => SetValue(TilesVersionProperty, value);
    }

    public bool IsPlacingRegion
    {
        get => GetValue(IsPlacingRegionProperty);
        set => SetValue(IsPlacingRegionProperty, value);
    }

    public string? PendingRegionShapeKind
    {
        get => GetValue(PendingRegionShapeKindProperty);
        set => SetValue(PendingRegionShapeKindProperty, value);
    }

    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <summary>Centres the whole map in the viewport at the largest zoom that still fits.</summary>
    public void FitToView()
    {
        var document = Document;
        if (document is null || Bounds.Width < 8 || Bounds.Height < 8)
        {
            _needsFit = true;
            return;
        }

        var zoom = Math.Min(
            (Bounds.Width - 32) / document.Width,
            (Bounds.Height - 32) / document.Height);

        _skipZoomAnchor = true;
        SetCurrentValue(ZoomProperty, Math.Clamp(zoom, MinZoom, MaxZoom));
        _skipZoomAnchor = false;
        CenterView();
        _needsFit = false;
    }

    public void CenterView()
    {
        var document = Document;
        if (document is null)
        {
            return;
        }

        _origin = new Point(
            Math.Round((Bounds.Width - document.Width * Zoom) / 2),
            Math.Round((Bounds.Height - document.Height * Zoom) / 2));

        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == DocumentProperty)
        {
            var hadShape = _shapeStart is not null;
            _needsFit = true;
            _hover = null;
            _painting = false;
            _spaceHeld = false;
            _shapeStart = null;
            _shapeEnd = null;
            _draggingRegionId = null;
            _regionDragMoved = false;
            _pointerPosition = null;
            if (hadShape)
            {
                ShapePreviewChanged?.Invoke(this, new ShapePreviewEventArgs(false, 0, 0));
            }

            FitToView();
            InvalidateVisual();
            return;
        }

        if (change.Property == IsPlacingRegionProperty || change.Property == ShowRegionsProperty)
        {
            if (!IsPlacingRegion && change.Property == IsPlacingRegionProperty)
            {
                _pointerPosition = null;
            }

            UpdatePointerCursor(_pointerPosition);
            InvalidateVisual();
        }

        if (change.Property == ZoomProperty && !_needsFit)
        {
            // The toolbar changes the zoom without knowing where the view is, so anchor the change on
            // the viewport centre; otherwise the map slides out of view on every zoom step.
            if (!_skipZoomAnchor)
            {
                AnchorZoom(change.GetOldValue<double>(), change.GetNewValue<double>());
            }

            InvalidateVisual();
        }
    }

    private void AnchorZoom(double previousZoom, double zoom)
    {
        if (previousZoom <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var anchor = new Point((centre.X - _origin.X) / previousZoom, (centre.Y - _origin.Y) / previousZoom);
        _origin = new Point(centre.X - anchor.X * zoom, centre.Y - anchor.Y * zoom);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        if (_needsFit)
        {
            FitToView();
            return;
        }

        CenterView();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);

        context.FillRectangle(_outsideBackground, bounds);

        var document = Document;
        if (document is null)
        {
            return;
        }

        using var clip = context.PushClip(bounds);

        var mapRect = new Rect(_origin, new Size(document.Width * Zoom, document.Height * Zoom));
        context.FillRectangle(_mapBackground, mapRect);

        DrawTiles(context, document, mapRect);

        if (ShowGrid)
        {
            DrawGrid(context, document, mapRect);
        }

        if (ShowChunkBorders)
        {
            DrawChunkBorders(context, document, mapRect);
        }

        if (ShowRegions)
        {
            DrawRegions(context, document);
        }

        DrawPlacementGhost(context, document);

        context.DrawRectangle(null, _mapBorderPen, mapRect);

        DrawPreview(context);
        DrawHover(context);
    }

    private void DrawTiles(DrawingContext context, MapDocument document, Rect mapRect)
    {
        var zoom = Zoom;
        var clip = new Rect(0, 0, Bounds.Width, Bounds.Height);

        var firstX = Math.Max(0, (int)Math.Floor((clip.X - _origin.X) / zoom));
        var firstY = Math.Max(0, (int)Math.Floor((clip.Y - _origin.Y) / zoom));
        var lastX = Math.Min(document.Width - 1, (int)Math.Ceiling((clip.Right - _origin.X) / zoom));
        var lastY = Math.Min(document.Height - 1, (int)Math.Ceiling((clip.Bottom - _origin.Y) / zoom));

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

        for (var y = firstY; y <= lastY; y++)
        for (var x = firstX; x <= lastX; x++)
        {
            var gid = document.Tiles[x, y];
            if (gid == 0)
            {
                continue;
            }

            var destination = TileRect(x, y);

            var tileset = document.Resolve(gid);
            if (tileset?.Image is null)
            {
                context.FillRectangle(_missingTileBrush, destination);
                continue;
            }

            var baseLocalId = tileset.LocalId(gid);
            var localId = tileset.Compiled is { } compiled
                ? AutoTileResolver.ResolveLocalId(x, y, compiled, baseLocalId, GetGroupAt, IsInside)
                : baseLocalId;

            context.DrawImage(
                tileset.Image,
                ToRect(tileset.SourceRect(localId)),
                destination);

            if (tileset.Compiled is { } compiledOverlays)
            {
                AutoTileResolver.CollectOverlays(x, y, compiledOverlays, baseLocalId, GetGroupAt, IsInside, _overlayScratch);
                for (var i = 0; i < _overlayScratch.Count; i++)
                {
                    var overlay = _overlayScratch[i];
                    context.DrawImage(
                        tileset.Image,
                        ToRect(tileset.SourceRect(overlay.LocalId)),
                        destination);
                }
            }
        }
    }

    private void DrawGrid(DrawingContext context, MapDocument document, Rect mapRect)
    {
        var zoom = Zoom;
        // Only where a tile would be thinner than the line itself does the grid turn into a hatch
        // that hides the map; anything denser than that gets a fainter line instead of disappearing,
        // so the Grid checkbox always has a visible effect.
        if (zoom < 8)
        {
            return;
        }

        var pen = zoom < 16 ? _gridPenDense : _gridPen;
        var firstX = Math.Max(1, (int)Math.Floor((0 - _origin.X) / zoom));
        var lastX = Math.Min(document.Width, (int)Math.Ceiling((Bounds.Width - _origin.X) / zoom));
        for (var x = firstX; x <= lastX; x++)
        {
            var px = Math.Round(_origin.X + x * zoom) + 0.5;
            context.DrawLine(pen, new Point(px, mapRect.Y), new Point(px, mapRect.Bottom));
        }

        var firstY = Math.Max(1, (int)Math.Floor((0 - _origin.Y) / zoom));
        var lastY = Math.Min(document.Height, (int)Math.Ceiling((Bounds.Height - _origin.Y) / zoom));
        for (var y = firstY; y <= lastY; y++)
        {
            var py = Math.Round(_origin.Y + y * zoom) + 0.5;
            context.DrawLine(pen, new Point(mapRect.X, py), new Point(mapRect.Right, py));
        }
    }

    private void DrawChunkBorders(DrawingContext context, MapDocument document, Rect mapRect)
    {
        var zoom = Zoom;
        var chunkSize = Math.Clamp(ChunkSize, MinChunkSize, MaxChunkSize);

        for (var x = chunkSize; x < document.Width; x += chunkSize)
        {
            var px = Math.Round(_origin.X + x * zoom) + 0.5;
            if (px < 0 || px > Bounds.Width)
            {
                continue;
            }

            context.DrawLine(_chunkPen, new Point(px, mapRect.Y), new Point(px, mapRect.Bottom));
        }

        for (var y = chunkSize; y < document.Height; y += chunkSize)
        {
            var py = Math.Round(_origin.Y + y * zoom) + 0.5;
            if (py < 0 || py > Bounds.Height)
            {
                continue;
            }

            context.DrawLine(_chunkPen, new Point(mapRect.X, py), new Point(mapRect.Right, py));
        }
    }

    /// <summary>Region shapes use world units; one tile is 32 units regardless of the tileset.</summary>
    private void DrawRegions(DrawingContext context, MapDocument document)
    {
        if (document.Regions.Count == 0)
        {
            return;
        }

        var scale = Zoom / 32d;
        var selectedId = SelectedRegionId;

        for (var index = 0; index < document.Regions.Count; index++)
        {
            var region = document.Regions[index];
            var color = _regionColors[index % _regionColors.Length];
            var selected = !string.IsNullOrEmpty(selectedId) &&
                           string.Equals(region.Id, selectedId, StringComparison.Ordinal);
            var fill = new SolidColorBrush(Color.FromArgb(selected ? (byte)0x4D : (byte)0x26, color.R, color.G, color.B));
            var pen = new Pen(
                new SolidColorBrush(Color.FromArgb(selected ? (byte)0xFF : (byte)0xCC, color.R, color.G, color.B)),
                selected ? 2d : 1.25d);

            Point labelAt;
            switch (region.Shape)
            {
                case PointRegionShapeDef point:
                {
                    var center = WorldToScreen(point.Position, scale);
                    const double radius = 6;
                    var diamond = new StreamGeometry();
                    using (var geometry = diamond.Open())
                    {
                        geometry.BeginFigure(new Point(center.X, center.Y - radius));
                        geometry.LineTo(new Point(center.X + radius, center.Y));
                        geometry.LineTo(new Point(center.X, center.Y + radius));
                        geometry.LineTo(new Point(center.X - radius, center.Y));
                        geometry.EndFigure(true);
                    }

                    context.DrawGeometry(fill, pen, diamond);
                    labelAt = new Point(center.X + radius + 4, center.Y - radius - 14);
                    break;
                }

                case RectRegionShapeDef rect:
                {
                    var corner = WorldToScreen(rect.Position, scale);
                    var width = Math.Max(1, (double)(decimal)rect.Size.X * scale);
                    var height = Math.Max(1, (double)(decimal)rect.Size.Y * scale);
                    var screen = new Rect(corner.X, corner.Y, width, height);
                    context.DrawRectangle(fill, pen, screen);
                    labelAt = new Point(screen.X + 3, screen.Y + 2);
                    break;
                }

                case CircleRegionShapeDef circle:
                {
                    var center = WorldToScreen(circle.Position, scale);
                    var radius = Math.Max(1, (double)(decimal)circle.Radius * scale);
                    context.DrawEllipse(fill, pen, center, radius, radius);
                    labelAt = new Point(center.X + radius * 0.7071 + 3, center.Y - radius * 0.7071 - 14);
                    break;
                }

                default:
                    continue;
            }

            if (!string.IsNullOrWhiteSpace(region.Id))
            {
                var text = new FormattedText(
                    region.Id,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(FontFamily.Default),
                    11,
                    new SolidColorBrush(color));
                context.DrawText(text, labelAt);
            }
        }
    }

    private Point WorldToScreen(Vector2d position, double scale)
        => new(
            _origin.X + (double)(decimal)position.X * scale,
            _origin.Y + (double)(decimal)position.Y * scale);

    /// <summary>Shows where the pending region will land while click-to-place mode is active.</summary>
    private void DrawPlacementGhost(DrawingContext context, MapDocument document)
    {
        if (!IsPlacingRegion || _pointerPosition is not { } pointer)
        {
            return;
        }

        var mapRect = new Rect(_origin, new Size(document.Width * Zoom, document.Height * Zoom));
        if (!mapRect.Contains(pointer))
        {
            return;
        }

        var scale = Zoom / 32d;
        var (worldX, worldY) = WorldAt(pointer);
        var snappedX = Math.Round(worldX, MidpointRounding.AwayFromZero);
        var snappedY = Math.Round(worldY, MidpointRounding.AwayFromZero);
        var position = new Vector2d((Fixed64)(decimal)snappedX, (Fixed64)(decimal)snappedY);
        var color = Color.Parse("#5CC0FF");
        var fill = new SolidColorBrush(Color.FromArgb(0x40, color.R, color.G, color.B));
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(0xDD, color.R, color.G, color.B)), 1.5);

        switch (PendingRegionShapeKind)
        {
            case "rect":
            {
                var corner = new Point(
                    _origin.X + (snappedX - 32) * scale,
                    _origin.Y + (snappedY - 32) * scale);
                context.DrawRectangle(fill, pen, new Rect(corner.X, corner.Y, 64 * scale, 64 * scale));
                break;
            }

            case "circle":
            {
                var center = WorldToScreen(position, scale);
                var radius = Math.Max(1, 64 * scale);
                context.DrawEllipse(fill, pen, center, radius, radius);
                break;
            }

            default:
            {
                var center = WorldToScreen(position, scale);
                const double radius = 6;
                var diamond = new StreamGeometry();
                using (var geometry = diamond.Open())
                {
                    geometry.BeginFigure(new Point(center.X, center.Y - radius));
                    geometry.LineTo(new Point(center.X + radius, center.Y));
                    geometry.LineTo(new Point(center.X, center.Y + radius));
                    geometry.LineTo(new Point(center.X - radius, center.Y));
                    geometry.EndFigure(true);
                }

                context.DrawGeometry(fill, pen, diamond);
                break;
            }
        }
    }

    private (double X, double Y) WorldAt(Point point)
    {
        var scale = Zoom / 32d;
        return ((point.X - _origin.X) / scale, (point.Y - _origin.Y) / scale);
    }

    private static (double X, double Y) RegionPosition(RegionShapeDef shape) => shape switch
    {
        PointRegionShapeDef point => ((double)(decimal)point.Position.X, (double)(decimal)point.Position.Y),
        RectRegionShapeDef rect => ((double)(decimal)rect.Position.X, (double)(decimal)rect.Position.Y),
        CircleRegionShapeDef circle => ((double)(decimal)circle.Position.X, (double)(decimal)circle.Position.Y),
        _ => (0, 0),
    };

    private RegionDef? HitTestRegion(MapDocument document, Point point)
    {
        if (!ShowRegions || document.Regions.Count == 0)
        {
            return null;
        }

        var scale = Zoom / 32d;
        for (var index = document.Regions.Count - 1; index >= 0; index--)
        {
            var region = document.Regions[index];
            switch (region.Shape)
            {
                case PointRegionShapeDef pointShape:
                {
                    var center = WorldToScreen(pointShape.Position, scale);
                    if (Distance(center, point) <= 8)
                    {
                        return region;
                    }

                    break;
                }

                case RectRegionShapeDef rectShape:
                {
                    var corner = WorldToScreen(rectShape.Position, scale);
                    var width = Math.Max(1, (double)(decimal)rectShape.Size.X * scale);
                    var height = Math.Max(1, (double)(decimal)rectShape.Size.Y * scale);
                    var screen = new Rect(corner.X, corner.Y, width, height).Inflate(4);
                    if (screen.Contains(point))
                    {
                        return region;
                    }

                    break;
                }

                case CircleRegionShapeDef circleShape:
                {
                    var center = WorldToScreen(circleShape.Position, scale);
                    var radius = Math.Max(1, (double)(decimal)circleShape.Radius * scale) + 4;
                    if (Distance(center, point) <= radius)
                    {
                        return region;
                    }

                    break;
                }
            }
        }

        return null;
    }

    private static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private void UpdatePointerCursor(Point? point)
    {
        if (_panning || _spaceHeld)
        {
            Cursor = _panCursor;
            return;
        }

        if (_draggingRegionId is not null)
        {
            Cursor = _regionCursor;
            return;
        }

        if (IsPlacingRegion)
        {
            Cursor = _defaultCursor;
            return;
        }

        Cursor = point is { } position && Document is { } document && HitTestRegion(document, position) is not null
            ? _regionCursor
            : _defaultCursor;
    }

    private void DrawHover(DrawingContext context)
    {
        if (_hover is not { } hover || Document is not { } document || !document.IsInside(hover.X, hover.Y))
        {
            return;
        }

        var single = TileRect(hover);
        if (single.Width < 4)
        {
            return;
        }

        if (Tool is MapTool.Paint or MapTool.Erase && BrushSize > 1)
        {
            var offset = -(BrushSize / 2);
            var minX = Math.Max(0, hover.X + offset);
            var maxX = Math.Min(document.Width - 1, hover.X + offset + BrushSize - 1);
            var minY = Math.Max(0, hover.Y + offset);
            var maxY = Math.Min(document.Height - 1, hover.Y + offset + BrushSize - 1);

            if (minX <= maxX && minY <= maxY)
            {
                var topLeft = TileRect(minX, minY);
                var bottomRight = TileRect(maxX, maxY);
                var footprint = new Rect(
                    topLeft.X,
                    topLeft.Y,
                    bottomRight.Right - topLeft.X,
                    bottomRight.Bottom - topLeft.Y);
                context.FillRectangle(_brushHoverFill, footprint);
                context.DrawRectangle(null, _hoverPen, footprint.Deflate(0.5));
                return;
            }
        }

        context.DrawRectangle(null, _hoverPen, single.Deflate(0.5));
    }

    private void DrawPreview(DrawingContext context)
    {
        if (_shapeStart is not { } start || _shapeEnd is not { } end || Document is not { } document)
        {
            return;
        }

        foreach (var tile in TileGeometry.Shape(start, end, Tool, _shapeFill))
        {
            if (!document.IsInside(tile.X, tile.Y))
            {
                continue;
            }

            var rect = TileRect(tile);
            context.FillRectangle(_previewFill, rect);
            context.DrawRectangle(null, _previewPen, rect.Deflate(0.5));
        }
    }

    private bool _shapeFill;

    private Rect TileRect(IntPoint tile) => TileRect(tile.X, tile.Y);

    /// <summary>
    /// Snaps a tile's edges to whole device pixels: drawing each tile at a fractional offset leaves
    /// one-pixel seams at zoom levels such as 42%, which read as grid lines of their own.
    /// </summary>
    private Rect TileRect(int x, int y)
    {
        var left = Math.Round(_origin.X + x * Zoom);
        var top = Math.Round(_origin.Y + y * Zoom);
        var right = Math.Round(_origin.X + (x + 1) * Zoom);
        var bottom = Math.Round(_origin.Y + (y + 1) * Zoom);
        return new Rect(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }

    private IntPoint? TileAt(Point point)
    {
        var x = (int)Math.Floor((point.X - _origin.X) / Zoom);
        var y = (int)Math.Floor((point.Y - _origin.Y) / Zoom);
        return new IntPoint(x, y);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        var document = Document;
        if (document is null)
        {
            return;
        }

        Focus();
        var point = e.GetPosition(this);
        var properties = e.GetCurrentPoint(this).Properties;

        if (properties.IsMiddleButtonPressed || (properties.IsLeftButtonPressed && _spaceHeld))
        {
            _panning = true;
            _panAnchor = point;
            _panOrigin = _origin;
            UpdatePointerCursor(point);
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (properties.IsRightButtonPressed)
        {
            if (IsPlacingRegion)
            {
                RegionPlacementCancelled?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                return;
            }

            if (_shapeStart is not null)
            {
                CancelActiveShape();
                e.Pointer.Capture(null);
                e.Handled = true;
                return;
            }
        }

        if (!properties.IsLeftButtonPressed)
        {
            return;
        }

        if (IsPlacingRegion)
        {
            var mapRect = new Rect(_origin, new Size(document.Width * Zoom, document.Height * Zoom));
            if (mapRect.Contains(point))
            {
                var (worldX, worldY) = WorldAt(point);
                RegionPlaced?.Invoke(
                    this,
                    new RegionPlacementEventArgs(
                        Math.Round(worldX, MidpointRounding.AwayFromZero),
                        Math.Round(worldY, MidpointRounding.AwayFromZero)));
            }

            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            if (TileAt(point) is { } altTile && document.IsInside(altTile.X, altTile.Y))
            {
                GidQuickPicked?.Invoke(this, document.Get(altTile.X, altTile.Y));
                e.Handled = true;
            }

            return;
        }

        if (HitTestRegion(document, point) is { } region)
        {
            var (regionX, regionY) = RegionPosition(region.Shape);
            _draggingRegionId = region.Id;
            _regionDragStart = point;
            _regionDragOriginX = regionX;
            _regionDragOriginY = regionY;
            _regionDragX = Math.Round(regionX, MidpointRounding.AwayFromZero);
            _regionDragY = Math.Round(regionY, MidpointRounding.AwayFromZero);
            _regionDragMoved = false;
            RegionSelected?.Invoke(this, region.Id);
            e.Pointer.Capture(this);
            e.Handled = true;
            UpdatePointerCursor(point);
            return;
        }

        if (TileAt(point) is not { } tile)
        {
            return;
        }

        e.Pointer.Capture(this);
        e.Handled = true;

        switch (Tool)
        {
            case MapTool.Paint:
            case MapTool.Erase:
                _painting = true;
                _strokeChanges.Clear();
                _strokePrevious = tile;
                ApplyBrush(document, tile);
                break;

            case MapTool.Fill:
                FloodFill(document, tile);
                break;

            case MapTool.Pick:
                GidPicked?.Invoke(this, document.Get(tile.X, tile.Y));
                break;

            case MapTool.Line:
            case MapTool.Rectangle:
            case MapTool.Ellipse:
                _shapeStart = tile;
                _shapeEnd = tile;
                _shapeFill = FillShapes ^ e.KeyModifiers.HasFlag(KeyModifiers.Shift);
                ShapePreviewChanged?.Invoke(this, new ShapePreviewEventArgs(true, 1, 1));
                InvalidateVisual();
                break;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        var document = Document;
        if (document is null)
        {
            return;
        }

        var point = e.GetPosition(this);
        _pointerPosition = point;

        if (_panning)
        {
            _origin = new Point(
                _panOrigin.X + (point.X - _panAnchor.X),
                _panOrigin.Y + (point.Y - _panAnchor.Y));
            InvalidateVisual();
            return;
        }

        if (_draggingRegionId is not null)
        {
            var scale = Zoom / 32d;
            var nextX = Math.Round(
                _regionDragOriginX + (point.X - _regionDragStart.X) / scale,
                MidpointRounding.AwayFromZero);
            var nextY = Math.Round(
                _regionDragOriginY + (point.Y - _regionDragStart.Y) / scale,
                MidpointRounding.AwayFromZero);
            if (Math.Abs(nextX - _regionDragX) > 0.0001 || Math.Abs(nextY - _regionDragY) > 0.0001)
            {
                _regionDragX = nextX;
                _regionDragY = nextY;
                _regionDragMoved = true;
                RegionMoved?.Invoke(this, new RegionMoveEventArgs(_draggingRegionId, nextX, nextY));
            }

            UpdatePointerCursor(point);
            return;
        }

        if (IsPlacingRegion)
        {
            InvalidateVisual();
        }

        UpdatePointerCursor(point);

        var tile = TileAt(point);
        UpdateHover(document, tile);

        if (tile is not { } current)
        {
            return;
        }

        if (_painting)
        {
            if (_strokePrevious is { } previous && previous != current)
            {
                foreach (var step in TileGeometry.Line(previous, current).Skip(1))
                {
                    ApplyBrush(document, step);
                }
            }
            else if (_strokePrevious is null)
            {
                ApplyBrush(document, current);
            }

            _strokePrevious = current;
            return;
        }

        if (_shapeStart is { } start)
        {
            _shapeEnd = current;
            _shapeFill = FillShapes ^ e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            ShapePreviewChanged?.Invoke(
                this,
                new ShapePreviewEventArgs(
                    true,
                    Math.Abs(current.X - start.X) + 1,
                    Math.Abs(current.Y - start.Y) + 1));
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        var document = Document;

        if (_draggingRegionId is not null)
        {
            var moved = _regionDragMoved;
            _draggingRegionId = null;
            _regionDragMoved = false;
            e.Pointer.Capture(null);
            UpdatePointerCursor(e.GetPosition(this));
            InvalidateVisual();
            if (moved)
            {
                MapEdited?.Invoke(this, EventArgs.Empty);
            }

            e.Handled = true;
            return;
        }

        if (_panning)
        {
            _panning = false;
            UpdatePointerCursor(e.GetPosition(this));
            e.Pointer.Capture(null);
            return;
        }

        if (_painting)
        {
            _painting = false;
            _strokePrevious = null;
            e.Pointer.Capture(null);
            if (_strokeChanges.Count > 0)
            {
                var batch = _strokeChanges.ToArray();
                _strokeChanges.Clear();
                TileBatchCommitted?.Invoke(this, batch);
            }

            MapEdited?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (document is not null && _shapeStart is { } start && _shapeEnd is { } end)
        {
            var changes = new List<TileCellChange>();
            var gid = Tool == MapTool.Erase ? (ushort)0 : (ushort)SelectedGid;
            foreach (var tile in TileGeometry.Shape(start, end, Tool, _shapeFill))
            {
                if (!document.IsInside(tile.X, tile.Y))
                {
                    continue;
                }

                var old = document.Get(tile.X, tile.Y);
                if (SetTile(document, tile, gid))
                {
                    changes.Add(new TileCellChange(tile.X, tile.Y, old, gid));
                }
            }

            _shapeStart = null;
            _shapeEnd = null;
            e.Pointer.Capture(null);
            ShapePreviewChanged?.Invoke(this, new ShapePreviewEventArgs(false, 0, 0));
            InvalidateVisual();

            if (changes.Count > 0)
            {
                TileBatchCommitted?.Invoke(this, changes);
                MapEdited?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        var document = Document;
        if (document is null || e.Delta.Y == 0)
        {
            return;
        }

        var point = e.GetPosition(this);
        var before = new Point((point.X - _origin.X) / Zoom, (point.Y - _origin.Y) / Zoom);
        var factor = e.Delta.Y > 0 ? 1.2 : 1 / 1.2;
        var zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);

        if (Math.Abs(zoom - Zoom) < 0.001)
        {
            return;
        }

        _skipZoomAnchor = true;
        SetCurrentValue(ZoomProperty, zoom);
        _skipZoomAnchor = false;
        _origin = new Point(point.X - before.X * zoom, point.Y - before.Y * zoom);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        _pointerPosition = null;
        UpdatePointerCursor(null);
        HoverChanged?.Invoke(this, new TileHoverEventArgs(-1, -1, false));
        InvalidateVisual();
    }

    public bool CancelActiveShape()
    {
        if (_shapeStart is null)
        {
            return false;
        }

        _shapeStart = null;
        _shapeEnd = null;
        ShapePreviewChanged?.Invoke(this, new ShapePreviewEventArgs(false, 0, 0));
        InvalidateVisual();
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Key.Space && !_spaceHeld)
        {
            _spaceHeld = true;
            UpdatePointerCursor(_pointerPosition);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (IsPlacingRegion)
            {
                RegionPlacementCancelled?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
            else if (CancelActiveShape())
            {
                e.Handled = true;
            }
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);

        if (e.Key == Key.Space && _spaceHeld)
        {
            _spaceHeld = false;
            UpdatePointerCursor(_pointerPosition);
            e.Handled = true;
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        if (_spaceHeld)
        {
            _spaceHeld = false;
            UpdatePointerCursor(null);
        }
    }

    private void UpdateHover(MapDocument document, IntPoint? tile)
    {
        if (tile is not { } value)
        {
            if (_hover is null)
            {
                return;
            }

            _hover = null;
            HoverChanged?.Invoke(this, new TileHoverEventArgs(-1, -1, false));
            InvalidateVisual();
            return;
        }

        if (_hover == value)
        {
            return;
        }

        _hover = value;
        HoverChanged?.Invoke(this, new TileHoverEventArgs(value.X, value.Y, document.IsInside(value.X, value.Y)));

        if (Zoom >= 8)
        {
            InvalidateVisual();
        }
    }

    private void ApplyBrush(MapDocument document, IntPoint tile)
    {
        var gid = Tool == MapTool.Erase ? (ushort)0 : (ushort)Math.Max(0, SelectedGid);
        var anyChanged = false;

        foreach (var cell in TileGeometry.BrushFootprint(tile, BrushSize))
        {
            if (!document.IsInside(cell.X, cell.Y))
            {
                continue;
            }

            var old = document.Get(cell.X, cell.Y);
            if (SetTile(document, cell, gid))
            {
                _strokeChanges.Add(new TileCellChange(cell.X, cell.Y, old, gid));
                anyChanged = true;
            }
        }

        if (anyChanged)
        {
            InvalidateVisual();
        }
    }

    private static bool SetTile(MapDocument document, IntPoint tile, ushort gid)
        => document.Set(tile.X, tile.Y, gid);

    private void FloodFill(MapDocument document, IntPoint origin)
    {
        if (!document.IsInside(origin.X, origin.Y))
        {
            return;
        }

        var target = document.Get(origin.X, origin.Y);
        var gid = (ushort)Math.Max(0, SelectedGid);
        if (target == gid)
        {
            return;
        }

        var changes = new List<TileCellChange>();
        var pending = new Stack<(int X, int Y)>();
        pending.Push((origin.X, origin.Y));

        while (pending.Count > 0)
        {
            var (px, py) = pending.Pop();
            if (!document.IsInside(px, py) || document.Get(px, py) != target)
            {
                continue;
            }

            document.Set(px, py, gid);
            changes.Add(new TileCellChange(px, py, target, gid));

            pending.Push((px + 1, py));
            pending.Push((px - 1, py));
            pending.Push((px, py + 1));
            pending.Push((px, py - 1));
        }

        if (changes.Count == 0)
        {
            return;
        }

        InvalidateVisual();
        TileBatchCommitted?.Invoke(this, changes);
        MapEdited?.Invoke(this, EventArgs.Empty);
    }

    private static double CoerceZoom(AvaloniaObject sender, double value)
        => double.IsFinite(value) ? Math.Clamp(value, MinZoom, MaxZoom) : 32d;

    private static int CoerceChunkSize(AvaloniaObject sender, int value)
        => Math.Clamp(value, MinChunkSize, MaxChunkSize);

    private static int CoerceBrushSize(AvaloniaObject sender, int value)
        => Math.Clamp(value, MinBrushSize, MaxBrushSize);

    private static Rect ToRect(PixelRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}
