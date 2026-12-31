using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.ViewModels;

/// <summary>One tile in the tileset palette.</summary>
public sealed partial class TilePaletteItem : ObservableObject
{
    private static readonly IBrush _selectedBrush = new ImmutableSolidColorBrush(Color.Parse("#5CC0FF"));
    private static readonly IBrush _idleBrush = new ImmutableSolidColorBrush(Color.Parse("#232B38"));

    private readonly MapEditorViewModel _owner;
    private readonly TilesetDocument _tileset;
    private readonly TileDataInfo? _data;

    public TilePaletteItem(MapEditorViewModel owner, TilesetDocument tileset, int localId, IImage? thumbnail)
    {
        _owner = owner;
        _tileset = tileset;
        Gid = tileset.Gid(localId);
        LocalId = localId;
        Thumbnail = thumbnail;
        _data = tileset.GetTileData(localId);
    }

    public ushort Gid { get; }

    public int LocalId { get; }

    public IImage? Thumbnail { get; }

    public string ToolTip
    {
        get
        {
            var detail = _data is null
                ? LocalizationService.Get("Editor.TileNoData")
                : string.Format(
                    CultureInfo.CurrentCulture,
                    LocalizationService.Get("Editor.TileTerrain"),
                    _data.Terrain)
                  + (string.IsNullOrEmpty(_data.Group) ? string.Empty : $", group: {_data.Group}")
                  + (string.IsNullOrEmpty(_data.Renderer)
                    ? string.Empty
                    : ", " + string.Format(
                        CultureInfo.CurrentCulture,
                        LocalizationService.Get("Editor.TileRenderer"),
                        _data.Renderer));

            return LocalizationService.Format("Editor.TileTooltip", _tileset.Id, LocalId, Gid, detail);
        }
    }

    public void RefreshLocalization() => OnPropertyChanged(nameof(ToolTip));

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public IBrush OutlineBrush => IsSelected ? _selectedBrush : _idleBrush;

    partial void OnIsSelectedChanged(bool value) => OnPropertyChanged(nameof(OutlineBrush));

    [RelayCommand]
    private void Select() => _owner.SelectGid(Gid);
}

/// <summary>Palette group for one tileset referenced by the map.</summary>
public sealed partial class TilesetPalette(
    MapEditorViewModel owner,
    TilesetDocument tileset,
    ObservableCollection<TilePaletteItem> tiles) : ObservableObject
{
    public TilesetDocument Tileset { get; } = tileset;

    public ObservableCollection<TilePaletteItem> Tiles { get; } = tiles;

    public string Header => Tileset.Id;

    public string Detail => $"{Tileset.FirstGid}–{Tileset.GidEnd - 1} · {Tileset.Columns}×{Tileset.Rows}";

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Detail));

        foreach (var tile in Tiles)
        {
            tile.RefreshLocalization();
        }
    }

    [RelayCommand]
    private void Remove() => owner.RemoveTileset(Tileset);
}

/// <summary>Editing state for one opened map.</summary>
public sealed partial class MapEditorViewModel : ObservableObject
{
    public const int MinMapDimension = 1;
    public const int MaxMapDimension = 512;
    private const double ReferenceZoom = 32;

    private readonly IMapFilePicker? _picker;
    private readonly MapUndoHistory _history = new();

    public MapEditorViewModel(EditorSession session, MapDocument document, IMapFilePicker? picker = null)
    {
        Session = session;
        Catalog = new TriggerTypeCatalog(session);
        Document = document;
        _picker = picker;
        IsDirty = document.IsDirty;
        _history.Changed += OnHistoryChanged;
        BuildPalette();
        TriggerLayer = new Triggers.TriggerLayerViewModel(this, document);
        SelectGid(Tilesets.Count > 0 && Tilesets[0].Tiles.Count > 0 ? Tilesets[0].Tiles[0].Gid : 0);
    }

    /// <summary>Raised when the view should recentre the canvas.</summary>
    public event EventHandler? FitRequested;

    /// <summary>Raised after a successful save.</summary>
    public event EventHandler? Saved;

    /// <summary>Raised when a save attempt fails so the host can display an error instead of crashing.</summary>
    public event EventHandler<Exception>? SaveFailed;

    /// <summary>Raised when the editor wants the host to display a transient status message.</summary>
    public event EventHandler<string>? StatusChanged;

    public Exception? LastSaveError { get; private set; }

    public EditorSession Session { get; private set; }

    public TriggerTypeCatalog Catalog { get; private set; }

    public MapDocument Document { get; }

    public MapUndoHistory History => _history;

    public bool CanUndo => _history.CanUndo;

    public bool CanRedo => _history.CanRedo;

    public ObservableCollection<TilesetPalette> Tilesets { get; } = [];

    /// <summary>Editing state for the map's regions, variables and triggers.</summary>
    public Triggers.TriggerLayerViewModel TriggerLayer { get; }

    [ObservableProperty]
    public partial MapTool Tool { get; set; } = MapTool.Paint;

    [ObservableProperty]
    public partial int SelectedGid { get; set; }

    [ObservableProperty]
    public partial bool ShowGrid { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowChunkBorders { get; set; } = true;

    [ObservableProperty]
    public partial int ChunkSize { get; set; } = TileCanvas.DefaultChunkSize;

    [ObservableProperty]
    public partial bool FillShapes { get; set; }

    [ObservableProperty]
    public partial int BrushSize { get; set; } = 1;

    public string BrushSizeText => $"{BrushSize}×{BrushSize}";

    [ObservableProperty]
    public partial bool ShowTilesetPanel { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowTriggerPanel { get; set; } = true;

    [ObservableProperty]
    public partial string ShapeSizeText { get; set; } = string.Empty;

    public bool HasShapeSize => !string.IsNullOrEmpty(ShapeSizeText);

    [ObservableProperty]
    public partial bool ShowRegions { get; set; } = true;

    /// <summary>Incremented whenever region shapes change so the canvas repaints its overlay.</summary>
    [ObservableProperty]
    public partial int RegionsVersion { get; set; }

    /// <summary>Incremented whenever tiles change outside direct canvas gestures.</summary>
    [ObservableProperty]
    public partial int TilesVersion { get; set; }

    [ObservableProperty]
    public partial double Zoom { get; set; } = ReferenceZoom;

    /// <summary>Interface scale of the window; popups outside the layout transform use it themselves.</summary>
    [ObservableProperty]
    public partial double UiScale { get; set; } = 1;

    [ObservableProperty]
    public partial string CursorText { get; set; } = "—";

    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    public string FileName => Document.FilePath is null
        ? LocalizationService.Get("Editor.Untitled")
        : Path.GetFileName(Document.FilePath);

    public string MapSizeText => $"{Document.Width} × {Document.Height}";

    public string ZoomText => $"{Zoom / ReferenceZoom * 100:0}%";

    public string SelectedTileText
    {
        get
        {
            var tileset = Document.Resolve((ushort)Math.Max(0, SelectedGid));
            return tileset is null
                ? LocalizationService.Get("Editor.Empty")
                : $"{tileset.Id} #{tileset.LocalId((ushort)SelectedGid)}";
        }
    }

    public string ToolLabel => Tool switch
    {
        MapTool.Paint => LocalizationService.Get("Editor.Paint"),
        MapTool.Erase => LocalizationService.Get("Editor.Erase"),
        MapTool.Fill => LocalizationService.Get("Editor.Fill"),
        MapTool.Pick => LocalizationService.Get("Editor.Pick"),
        MapTool.Line => LocalizationService.Get("Editor.Line"),
        MapTool.Rectangle => LocalizationService.Get("Editor.Rectangle"),
        MapTool.Ellipse => LocalizationService.Get("Editor.Ellipse"),
        _ => Tool.ToString(),
    };

    /// <summary>Re-reads every translated string after the interface language changed.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(FileName));
        OnPropertyChanged(nameof(SelectedTileText));
        OnPropertyChanged(nameof(ToolLabel));

        foreach (var palette in Tilesets)
        {
            palette.RefreshLocalization();
        }

        TriggerLayer.RefreshLocalization();
    }

    public void NotifyRegionsChanged() => RegionsVersion++;

    public void NotifyTilesChanged() => TilesVersion++;

    public void RecordTileBatch(IReadOnlyList<TileCellChange> changes)
    {
        _history.RecordTileChanges(changes);
        ReportEdited();
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (!_history.Undo(Document))
        {
            return;
        }

        IsDirty = true;
        OnPropertyChanged(nameof(MapSizeText));
        NotifyTilesChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (!_history.Redo(Document))
        {
            return;
        }

        IsDirty = true;
        OnPropertyChanged(nameof(MapSizeText));
        NotifyTilesChanged();
    }

    [RelayCommand]
    private void FillSelected()
    {
        if (SelectedGid <= 0)
        {
            return;
        }

        var changes = Document.FillAll((ushort)SelectedGid);
        if (changes.Count == 0)
        {
            return;
        }

        _history.RecordTileChanges(changes);
        ReportEdited();
        NotifyTilesChanged();
    }

    [RelayCommand]
    private void ClearAll()
    {
        var changes = Document.ClearAll();
        if (changes.Count == 0)
        {
            return;
        }

        _history.RecordTileChanges(changes);
        ReportEdited();
        NotifyTilesChanged();
    }

    public bool ResizeMap(int width, int height)
    {
        var clampedW = Math.Clamp(width, MinMapDimension, MaxMapDimension);
        var clampedH = Math.Clamp(height, MinMapDimension, MaxMapDimension);
        if (clampedW == Document.Width && clampedH == Document.Height)
        {
            return false;
        }

        var oldTiles = Document.Resize(clampedW, clampedH);
        _history.RecordResize(oldTiles, Document.Tiles);
        IsDirty = true;
        OnPropertyChanged(nameof(MapSizeText));
        NotifyTilesChanged();
        FitView();
        StatusChanged?.Invoke(this, LocalizationService.Format("Status.Resized", clampedW, clampedH));
        return true;
    }

    public IReadOnlyList<string> ListAvailableTilesets()
    {
        var used = new HashSet<string>(
            Document.Tilesets.Select(tileset => tileset.Id),
            StringComparer.Ordinal);
        return TilesetLibrary.ListIds(Session)
            .Where(id => !used.Contains(id))
            .ToList();
    }

    public bool AddTileset(string tilesetRef, bool loadTextures = true)
    {
        if (string.IsNullOrWhiteSpace(tilesetRef) || Document.FindTileset(tilesetRef) is not null)
        {
            return false;
        }

        try
        {
            var loaded = TilesetLibrary.Load(Session, tilesetRef, loadImage: loadTextures);
            var placed = TilesetDocument.WithFirstGid(loaded, Document.NextFreeGid());
            Document.Tilesets.Add(placed);
            RebuildPalette();
            if (SelectedGid == 0 && placed.TileCount > 0)
            {
                SelectGid(placed.Gid(0));
            }

            ReportEdited();
            NotifyTilesChanged();
            StatusChanged?.Invoke(this, LocalizationService.Format("Status.TilesetAdded", tilesetRef));
            return true;
        }
        catch (Exception exception)
        {
            StatusChanged?.Invoke(this, LocalizationService.Format("Status.TilesetSkipped", tilesetRef, exception.Message));
            return false;
        }
    }

    public bool RemoveTileset(TilesetDocument tileset)
    {
        if (!Document.Tilesets.Remove(tileset))
        {
            return false;
        }

        var cleared = Document.ClearTilesetGids(tileset);
        if (cleared.Count > 0)
        {
            _history.RecordTileChanges(cleared);
        }

        RebuildPalette();
        if (tileset.Contains((ushort)Math.Max(0, SelectedGid)))
        {
            SelectGid(Tilesets.Count > 0 && Tilesets[0].Tiles.Count > 0 ? Tilesets[0].Tiles[0].Gid : 0);
        }

        ReportEdited();
        NotifyTilesChanged();
        StatusChanged?.Invoke(this, LocalizationService.Format("Status.TilesetRemoved", tileset.Id));
        return true;
    }

    public void ReloadFromSession(EditorSession newSession)
    {
        ArgumentNullException.ThrowIfNull(newSession);
        Session = newSession;
        Catalog = new TriggerTypeCatalog(newSession);

        for (var i = 0; i < Document.Tilesets.Count; i++)
        {
            var existing = Document.Tilesets[i];
            try
            {
                var reloaded = TilesetLibrary.Load(newSession, existing.Id);
                Document.Tilesets[i] = TilesetDocument.WithFirstGid(reloaded, existing.FirstGid);
            }
            catch (Exception)
            {
                Document.Tilesets[i] = new TilesetDocument
                {
                    Id = existing.Id,
                    FirstGid = existing.FirstGid,
                };
            }
        }

        RebuildPalette();
        SelectGid(SelectedGid);
        TriggerLayer.RefreshAfterReload();
        NotifyTilesChanged();
    }

    [RelayCommand]
    private async Task ExportPreviewAsync()
    {
        if (_picker is null)
        {
            return;
        }

        var stem = Document.FilePath is null
            ? Path.GetFileNameWithoutExtension(FileName)
            : Path.GetFileNameWithoutExtension(Document.FilePath);
        if (string.IsNullOrWhiteSpace(stem))
        {
            stem = "map";
        }

        var startDirectory = Document.FilePath is null ? null : Path.GetDirectoryName(Document.FilePath);
        var path = await _picker.PickPreviewToSaveAsync($"{stem}.png", startDirectory);
        if (path is null)
        {
            return;
        }

        try
        {
            ExportPreviewTo(path);
        }
        catch (Exception exception)
        {
            StatusChanged?.Invoke(this, LocalizationService.Format("Status.ExportFailed", exception.Message));
        }
    }

    public void ExportPreviewTo(string path)
    {
        MapPreviewExporter.ExportPng(Document, path);
        StatusChanged?.Invoke(this, LocalizationService.Format("Status.Exported", Path.GetFileName(path)));
    }

    public bool IsPaint => Tool == MapTool.Paint;

    public bool IsErase => Tool == MapTool.Erase;

    public bool IsFill => Tool == MapTool.Fill;

    public bool IsPick => Tool == MapTool.Pick;

    public bool IsLine => Tool == MapTool.Line;

    public bool IsRectangle => Tool == MapTool.Rectangle;

    public bool IsEllipse => Tool == MapTool.Ellipse;

    public bool IsShapeFillable => Tool is MapTool.Rectangle or MapTool.Ellipse;

    public bool IsBrushTool => Tool is MapTool.Paint or MapTool.Erase;

    [RelayCommand]
    private void SetTool(string? name)
    {
        if (Enum.TryParse<MapTool>(name, out var tool))
        {
            Tool = tool;
        }
    }

    [RelayCommand]
    private void IncreaseBrushSize() => BrushSize = Math.Min(TileCanvas.MaxBrushSize, BrushSize + 1);

    [RelayCommand]
    private void DecreaseBrushSize() => BrushSize = Math.Max(TileCanvas.MinBrushSize, BrushSize - 1);

    [RelayCommand]
    private void ResetBrushSize() => BrushSize = 1;

    [RelayCommand]
    private void ToggleFillShapes()
    {
        if (IsShapeFillable)
        {
            FillShapes = !FillShapes;
        }
    }

    public void SetShapePreview(bool active, int width, int height)
        => ShapeSizeText = active ? $"{width} × {height}" : string.Empty;

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Clamp(Zoom * 1.2, 3, 128);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Clamp(Zoom / 1.2, 3, 128);

    [RelayCommand]
    private void ZoomReset() => Zoom = ReferenceZoom;

    [RelayCommand]
    private void FitView()
    {
        FitRequested?.Invoke(this, EventArgs.Empty);
        OnPropertyChanged(nameof(ZoomText));
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        LastSaveError = null;
        if (Document.FilePath is null)
        {
            await SaveAsAsync();
            return;
        }

        TrySaveTo(Document.FilePath);
    }

    [RelayCommand]
    private async Task SaveAsAsync()
    {
        LastSaveError = null;
        if (_picker is null)
        {
            return;
        }

        var path = await _picker.PickMapToSaveAsync(FileName);
        if (path is null)
        {
            return;
        }

        TrySaveTo(path);
        OnPropertyChanged(nameof(FileName));
    }

    public void SaveTo(string path)
    {
        LastSaveError = null;
        MapFileService.Save(Session, Document, path);
        IsDirty = false;
        OnPropertyChanged(nameof(FileName));
        Saved?.Invoke(this, EventArgs.Empty);
    }

    private void TrySaveTo(string path)
    {
        try
        {
            SaveTo(path);
        }
        catch (Exception exception)
        {
            LastSaveError = exception;
            SaveFailed?.Invoke(this, exception);
        }
    }

    public void SelectGid(int gid)
    {
        SelectedGid = gid;

        foreach (var palette in Tilesets)
        foreach (var tile in palette.Tiles)
        {
            tile.IsSelected = tile.Gid == gid;
        }

        OnPropertyChanged(nameof(SelectedTileText));
    }

    public void SetHover(int x, int y, bool inside)
        => CursorText = inside ? $"{x}, {y}" : "—";

    public void ReportEdited()
    {
        if (!Document.IsDirty)
        {
            Document.IsDirty = true;
        }

        IsDirty = true;
    }

    partial void OnToolChanged(MapTool value)
    {
        OnPropertyChanged(nameof(ToolLabel));
        OnPropertyChanged(nameof(IsPaint));
        OnPropertyChanged(nameof(IsErase));
        OnPropertyChanged(nameof(IsFill));
        OnPropertyChanged(nameof(IsPick));
        OnPropertyChanged(nameof(IsLine));
        OnPropertyChanged(nameof(IsRectangle));
        OnPropertyChanged(nameof(IsEllipse));
        OnPropertyChanged(nameof(IsShapeFillable));
        OnPropertyChanged(nameof(IsBrushTool));
    }

    partial void OnChunkSizeChanged(int value)
    {
        var clamped = Math.Clamp(value, TileCanvas.MinChunkSize, TileCanvas.MaxChunkSize);
        if (clamped != value)
        {
            ChunkSize = clamped;
        }
    }

    partial void OnBrushSizeChanged(int value)
    {
        var clamped = Math.Clamp(value, TileCanvas.MinBrushSize, TileCanvas.MaxBrushSize);
        if (clamped != value)
        {
            BrushSize = clamped;
            return;
        }

        OnPropertyChanged(nameof(BrushSizeText));
    }

    partial void OnShapeSizeTextChanged(string value) => OnPropertyChanged(nameof(HasShapeSize));

    partial void OnZoomChanged(double value) => OnPropertyChanged(nameof(ZoomText));

    private void OnHistoryChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    private void RebuildPalette()
    {
        Tilesets.Clear();
        BuildPalette();
    }

    private void BuildPalette()
    {
        foreach (var tileset in Document.Tilesets)
        {
            var tiles = new ObservableCollection<TilePaletteItem>();

            if (tileset.PaletteTiles is { Length: > 0 } paletteTiles)
            {
                foreach (var localId in paletteTiles)
                {
                    if ((uint)localId >= (uint)tileset.TileCount)
                    {
                        continue;
                    }

                    var thumbnail = tileset.Image is null
                        ? null
                        : TryCrop(tileset, localId);

                    tiles.Add(new TilePaletteItem(this, tileset, localId, thumbnail));
                }
            }
            else
            {
                for (var localId = 0; localId < tileset.TileCount; localId++)
                {
                    var thumbnail = tileset.Image is null
                        ? null
                        : TryCrop(tileset, localId);

                    tiles.Add(new TilePaletteItem(this, tileset, localId, thumbnail));
                }
            }

            Tilesets.Add(new TilesetPalette(this, tileset, tiles));
        }
    }

    private static IImage? TryCrop(TilesetDocument tileset, int localId)
    {
        try
        {
            return new CroppedBitmap(tileset.Image!, tileset.SourceRect(localId));
        }
        catch (Exception)
        {
            return null;
        }
    }
}
