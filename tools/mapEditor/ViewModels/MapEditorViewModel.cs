using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.ViewModels;

/// <summary>One tile in the tileset palette.</summary>
public sealed partial class TilePaletteItem : ObservableObject
{
    private static readonly IBrush _selectedBrush = new SolidColorBrush(Color.Parse("#5CC0FF"));
    private static readonly IBrush _idleBrush = new SolidColorBrush(Color.Parse("#232B38"));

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
                    _data.Terrain) + (string.IsNullOrEmpty(_data.Renderer)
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
public sealed class TilesetPalette(TilesetDocument tileset, ObservableCollection<TilePaletteItem> tiles) : ObservableObject
{

    public TilesetDocument Tileset { get; } = tileset;

    public ObservableCollection<TilePaletteItem> Tiles { get; } = tiles;

    public string Header => Tileset.Id;

    public string Detail => LocalizationService.Format(
        "Editor.TilesetDetail",
        Tileset.FirstGid,
        Tileset.GidEnd - 1,
        Tileset.Columns,
        Tileset.Rows);

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Detail));

        foreach (var tile in Tiles)
        {
            tile.RefreshLocalization();
        }
    }
}

/// <summary>Editing state for one opened map.</summary>
public sealed partial class MapEditorViewModel : ObservableObject
{
    private const double ReferenceZoom = 32;

    private readonly IMapFilePicker? _picker;

    public MapEditorViewModel(EditorSession session, MapDocument document, IMapFilePicker? picker = null)
    {
        Session = session;
        Catalog = new TriggerTypeCatalog(session);
        Document = document;
        _picker = picker;
        IsDirty = document.IsDirty;
        BuildPalette();
        TriggerLayer = new Triggers.TriggerLayerViewModel(this, document);
        SelectGid(Tilesets.Count > 0 && Tilesets[0].Tiles.Count > 0 ? Tilesets[0].Tiles[0].Gid : 0);
    }

    /// <summary>Raised when the view should recentre the canvas.</summary>
    public event EventHandler? FitRequested;

    /// <summary>Raised after a successful save.</summary>
    public event EventHandler? Saved;

    public EditorSession Session { get; }

    public TriggerTypeCatalog Catalog { get; }

    public MapDocument Document { get; }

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
    public partial bool ShowRegions { get; set; } = true;

    /// <summary>Incremented whenever region shapes change so the canvas repaints its overlay.</summary>
    [ObservableProperty]
    public partial int RegionsVersion { get; set; }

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

    public bool IsPaint => Tool == MapTool.Paint;

    public bool IsErase => Tool == MapTool.Erase;

    public bool IsFill => Tool == MapTool.Fill;

    public bool IsPick => Tool == MapTool.Pick;

    public bool IsLine => Tool == MapTool.Line;

    public bool IsRectangle => Tool == MapTool.Rectangle;

    [RelayCommand]
    private void SetTool(string? name)
    {
        if (Enum.TryParse<MapTool>(name, out var tool))
        {
            Tool = tool;
        }
    }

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
        if (Document.FilePath is null)
        {
            await SaveAsAsync();
            return;
        }

        SaveTo(Document.FilePath);
    }

    [RelayCommand]
    private async Task SaveAsAsync()
    {
        if (_picker is null)
        {
            return;
        }

        var path = await _picker.PickMapToSaveAsync(FileName);
        if (path is null)
        {
            return;
        }

        SaveTo(path);
        OnPropertyChanged(nameof(FileName));
    }

    public void SaveTo(string path)
    {
        MapFileService.Save(Session, Document, path);
        IsDirty = false;
        OnPropertyChanged(nameof(FileName));
        Saved?.Invoke(this, EventArgs.Empty);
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
    }

    partial void OnZoomChanged(double value) => OnPropertyChanged(nameof(ZoomText));

    private void BuildPalette()
    {
        foreach (var tileset in Document.Tilesets)
        {
            var tiles = new ObservableCollection<TilePaletteItem>();

            for (var localId = 0; localId < tileset.TileCount; localId++)
            {
                var thumbnail = tileset.Image is null
                    ? null
                    : TryCrop(tileset, localId);

                tiles.Add(new TilePaletteItem(this, tileset, localId, thumbnail));
            }

            Tilesets.Add(new TilesetPalette(tileset, tiles));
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
