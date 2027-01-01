using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.ViewModels;

/// <summary>One tile cell displayed inside the TilesetDef editor grid.</summary>
public sealed partial class TilesetEditorTileItem : ObservableObject
{
    private static readonly IBrush _selectedBorder = new ImmutableSolidColorBrush(Color.Parse("#5CC0FF"));
    private static readonly IBrush _idleBorder = new ImmutableSolidColorBrush(Color.Parse("#232B38"));

    private readonly TilesetEditorViewModel _owner;

    public TilesetEditorTileItem(TilesetEditorViewModel owner, int localId, IImage? thumbnail, bool hasData)
    {
        _owner = owner;
        LocalId = localId;
        Thumbnail = thumbnail;
        HasData = hasData;
    }

    public int LocalId { get; }

    public IImage? Thumbnail { get; }

    [ObservableProperty]
    public partial bool HasData { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public IBrush BorderBrush => IsSelected ? _selectedBorder : _idleBorder;

    partial void OnIsSelectedChanged(bool value) => OnPropertyChanged(nameof(BorderBrush));

    [RelayCommand]
    private void Select() => _owner.SelectTile(LocalId);
}

/// <summary>ViewModel for authoring, previewing, and saving <see cref="TilesetDef"/> JSON files.</summary>
public sealed partial class TilesetEditorViewModel : ObservableObject, IDisposable
{
    private readonly Func<EditorSession> _sessionProvider;
    private readonly Func<bool> _reloadCallback;
    private readonly IMapFilePicker _picker;
    private readonly Dictionary<int, TileData> _tileData = [];

    private Bitmap? _textureBitmap;
    private int _textureOffsetX;
    private int _textureOffsetY;
    private string _sourceModId = "base";
    private bool _loading;
    private bool _loadingTile;

    public TilesetEditorViewModel(
        Func<EditorSession> sessionProvider,
        Func<bool> reloadCallback,
        IMapFilePicker picker,
        double uiScale = 1)
    {
        _sessionProvider = sessionProvider;
        _reloadCallback = reloadCallback;
        _picker = picker;
        UiScale = uiScale;

        RefreshCatalogs();

        if (TilesetIds.Count > 0)
        {
            SelectedTilesetId = TilesetIds[0];
        }
        else
        {
            NewTileset();
        }
    }

    private EditorSession Session => _sessionProvider();

    public double UiScale { get; }

    public ObservableCollection<string> TilesetIds { get; } = [];

    public ObservableCollection<string> TextureOptions { get; } = [];

    public ObservableCollection<string> TerrainOptions { get; } = [];

    public ObservableCollection<string> RendererOptions { get; } = [];

    public ObservableCollection<TilesetEditorTileItem> Tiles { get; } = [];

    [ObservableProperty]
    public partial string? SelectedTilesetId { get; set; }

    [ObservableProperty]
    public partial string? CurrentFilePath { get; set; }

    [ObservableProperty]
    public partial string TilesetId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TexturePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int ImageWidth { get; set; } = 128;

    [ObservableProperty]
    public partial int ImageHeight { get; set; } = 64;

    [ObservableProperty]
    public partial int TileWidth { get; set; } = 32;

    [ObservableProperty]
    public partial int TileHeight { get; set; } = 32;

    [ObservableProperty]
    public partial int LeftMargin { get; set; }

    [ObservableProperty]
    public partial int TopMargin { get; set; }

    [ObservableProperty]
    public partial int RightMargin { get; set; }

    [ObservableProperty]
    public partial int BottomMargin { get; set; }

    [ObservableProperty]
    public partial int HorizontalSpacing { get; set; }

    [ObservableProperty]
    public partial int VerticalSpacing { get; set; }

    [ObservableProperty]
    public partial int SelectedLocalId { get; set; } = -1;

    [ObservableProperty]
    public partial string TileTerrain { get; set; } = "ground";

    [ObservableProperty]
    public partial string TileRenderer { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TileRandomText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TileAnimationText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    public bool HasSelectedTile => SelectedLocalId >= 0;

    public string SelectedTileHeader => SelectedLocalId >= 0
        ? $"#{SelectedLocalId}"
        : "—";

    public string GridSummary
    {
        get
        {
            var cols = ComputeColumns();
            var rows = ComputeRows();
            return $"{cols} × {rows} ({cols * rows})";
        }
    }

    public string DefaultTilesetsDirectory
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Session.ContentOverrideDirectory))
            {
                return Path.Combine(Session.ContentOverrideDirectory, "Contents", "Tilesets");
            }

            return Path.GetDirectoryName(CurrentFilePath) ?? AppContext.BaseDirectory;
        }
    }

    partial void OnSelectedTilesetIdChanged(string? value)
    {
        if (_loading || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        LoadFromStore(value);
    }

    partial void OnTilesetIdChanged(string value) => MarkDirty();

    partial void OnTexturePathChanged(string value)
    {
        if (_loading) return;
        ReloadTexturePreview(autoSize: false);
        RebuildTiles();
        MarkDirty();
    }

    partial void OnImageWidthChanged(int value) => OnLayoutChanged();
    partial void OnImageHeightChanged(int value) => OnLayoutChanged();
    partial void OnTileWidthChanged(int value) => OnLayoutChanged();
    partial void OnTileHeightChanged(int value) => OnLayoutChanged();
    partial void OnLeftMarginChanged(int value) => OnLayoutChanged();
    partial void OnTopMarginChanged(int value) => OnLayoutChanged();
    partial void OnRightMarginChanged(int value) => OnLayoutChanged();
    partial void OnBottomMarginChanged(int value) => OnLayoutChanged();
    partial void OnHorizontalSpacingChanged(int value) => OnLayoutChanged();
    partial void OnVerticalSpacingChanged(int value) => OnLayoutChanged();

    partial void OnSelectedLocalIdChanged(int value)
    {
        OnPropertyChanged(nameof(HasSelectedTile));
        OnPropertyChanged(nameof(SelectedTileHeader));
    }

    partial void OnTileTerrainChanged(string value) => CommitSelectedTileData();
    partial void OnTileRendererChanged(string value) => CommitSelectedTileData();
    partial void OnTileRandomTextChanged(string value) => CommitSelectedTileData();
    partial void OnTileAnimationTextChanged(string value) => CommitSelectedTileData();

    [RelayCommand]
    public void NewTileset()
    {
        _loading = true;
        try
        {
            SelectedTilesetId = null;
            CurrentFilePath = null;
            _sourceModId = "base";
            TilesetId = "newTileset";
            TexturePath = TextureOptions.FirstOrDefault() ?? string.Empty;
            ImageWidth = 128;
            ImageHeight = 64;
            TileWidth = 32;
            TileHeight = 32;
            LeftMargin = 0;
            TopMargin = 0;
            RightMargin = 0;
            BottomMargin = 0;
            HorizontalSpacing = 0;
            VerticalSpacing = 0;
            _tileData.Clear();
            SelectedLocalId = -1;
            IsDirty = false;
        }
        finally
        {
            _loading = false;
        }

        ReloadTexturePreview(autoSize: true);
        RebuildTiles();
        SelectTile(Tiles.Count > 0 ? 0 : -1);
        StatusMessage = LocalizationService.Get("Tileset.StatusNew");
    }

    [RelayCommand]
    private async Task OpenFileAsync()
    {
        var path = await _picker.PickTilesetToOpenAsync(DefaultTilesetsDirectory);
        if (path is null)
        {
            return;
        }

        try
        {
            var def = TilesetFileService.LoadFromFile(Session, path);
            ApplyDefinition(def, path, "base");
            StatusMessage = LocalizationService.Format("Tileset.StatusLoaded", Path.GetFileName(path));
        }
        catch (Exception exception)
        {
            StatusMessage = LocalizationService.Format("Tileset.StatusError", exception.Message);
        }
    }

    [RelayCommand]
    private void AutoDetectSize()
    {
        ReloadTexturePreview(autoSize: true);
        RebuildTiles();
        MarkDirty();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(CurrentFilePath))
        {
            await SaveAsAsync();
            return;
        }

        SaveTo(CurrentFilePath);
    }

    [RelayCommand]
    private async Task SaveAsAsync()
    {
        var suggested = string.IsNullOrWhiteSpace(TilesetId) ? "tileset.json" : $"{TilesetId}.json";
        var path = await _picker.PickTilesetToSaveAsync(suggested, DefaultTilesetsDirectory);
        if (path is null)
        {
            return;
        }

        SaveTo(path);
    }

    public bool SaveTo(string path)
    {
        if (string.IsNullOrWhiteSpace(TilesetId))
        {
            StatusMessage = LocalizationService.Get("Tileset.ErrorIdRequired");
            return false;
        }

        if (string.IsNullOrWhiteSpace(TexturePath))
        {
            StatusMessage = LocalizationService.Get("Tileset.ErrorTextureRequired");
            return false;
        }

        try
        {
            CommitSelectedTileData();
            var def = BuildDefinition();
            TilesetFileService.Save(def, path);
            CurrentFilePath = Path.GetFullPath(path);
            IsDirty = false;

            var reloaded = _reloadCallback();
            RefreshCatalogs();
            StatusMessage = reloaded
                ? LocalizationService.Format("Tileset.StatusSavedReloaded", Path.GetFileName(path))
                : LocalizationService.Format("Tileset.StatusSaved", Path.GetFileName(path));
            return true;
        }
        catch (Exception exception)
        {
            StatusMessage = LocalizationService.Format("Tileset.StatusError", exception.Message);
            return false;
        }
    }

    public void SelectTile(int localId)
    {
        SelectedLocalId = localId;
        foreach (var tile in Tiles)
        {
            tile.IsSelected = tile.LocalId == localId;
        }

        _loadingTile = true;
        try
        {
            if (localId >= 0 && _tileData.TryGetValue(localId, out var data))
            {
                TileTerrain = string.IsNullOrWhiteSpace(data.Terrain) ? "ground" : data.Terrain;
                TileRenderer = data.Renderer ?? string.Empty;
                TileRandomText = data.Random is { Length: > 0 } r ? string.Join(", ", r) : string.Empty;
                TileAnimationText = data.Animation is { Length: > 0 } a ? string.Join(", ", a) : string.Empty;
            }
            else
            {
                TileTerrain = TerrainOptions.FirstOrDefault() ?? "ground";
                TileRenderer = string.Empty;
                TileRandomText = string.Empty;
                TileAnimationText = string.Empty;
            }
        }
        finally
        {
            _loadingTile = false;
        }
    }

    public TilesetDef BuildDefinition()
    {
        var def = new TilesetDef(TilesetId.Trim())
        {
            Width = Math.Max(1, ImageWidth),
            Height = Math.Max(1, ImageHeight),
            Texture = TexturePath.Trim(),
            TileWidth = Math.Max(1, TileWidth),
            TileHeight = Math.Max(1, TileHeight),
            LeftMargin = Math.Max(0, LeftMargin),
            TopMargin = Math.Max(0, TopMargin),
            RightMargin = Math.Max(0, RightMargin),
            BottomMargin = Math.Max(0, BottomMargin),
            HorizontalSpacing = Math.Max(0, HorizontalSpacing),
            VerticalSpacing = Math.Max(0, VerticalSpacing),
            TileData = [],
        };

        foreach (var (localId, data) in _tileData.OrderBy(pair => pair.Key))
        {
            if (HasCustomData(data))
            {
                def.TileData[localId.ToString(CultureInfo.InvariantCulture)] = data;
            }
        }

        return def;
    }

    public void Dispose()
    {
        _textureBitmap?.Dispose();
        _textureBitmap = null;
    }

    private void LoadFromStore(string reference)
    {
        try
        {
            var def = TilesetFileService.LoadFromStore(Session, reference, out var sourceModId);
            var diskPath = TilesetFileService.TryResolveDiskPath(Session, def, sourceModId);
            ApplyDefinition(def, diskPath, sourceModId);
            StatusMessage = diskPath is null
                ? LocalizationService.Format("Tileset.StatusLoadedReadOnly", reference)
                : LocalizationService.Format("Tileset.StatusLoaded", Path.GetFileName(diskPath));
        }
        catch (Exception exception)
        {
            StatusMessage = LocalizationService.Format("Tileset.StatusError", exception.Message);
        }
    }

    private void ApplyDefinition(TilesetDef def, string? diskPath, string sourceModId)
    {
        _loading = true;
        try
        {
            CurrentFilePath = diskPath;
            _sourceModId = string.IsNullOrWhiteSpace(sourceModId) ? "base" : sourceModId;
            TilesetId = def.Id;
            TexturePath = def.Texture;
            ImageWidth = def.Width > 0 ? def.Width : 128;
            ImageHeight = def.Height > 0 ? def.Height : 64;
            TileWidth = def.TileWidth > 0 ? def.TileWidth : 32;
            TileHeight = def.TileHeight > 0 ? def.TileHeight : 32;
            LeftMargin = Math.Max(0, def.LeftMargin);
            TopMargin = Math.Max(0, def.TopMargin);
            RightMargin = Math.Max(0, def.RightMargin);
            BottomMargin = Math.Max(0, def.BottomMargin);
            HorizontalSpacing = Math.Max(0, def.HorizontalSpacing);
            VerticalSpacing = Math.Max(0, def.VerticalSpacing);

            _tileData.Clear();
            foreach (var (key, value) in def.TileData)
            {
                if (int.TryParse(key, out var localId))
                {
                    _tileData[localId] = value;
                }
            }

            IsDirty = false;
        }
        finally
        {
            _loading = false;
        }

        ReloadTexturePreview(autoSize: false);
        RebuildTiles();
        SelectTile(Tiles.Count > 0 ? 0 : -1);
    }

    private void RefreshCatalogs()
    {
        _loading = true;
        try
        {
            var currentId = SelectedTilesetId;
            Sync(TilesetIds, TilesetLibrary.ListIds(Session));
            Sync(TextureOptions, TilesetFileService.DiscoverTextures(Session));
            Sync(TerrainOptions, TilesetFileService.ListTerrainIds(Session));

            List<string> renderers =
            [
                string.Empty,
                .. TilesetFileService.ListTileRendererIds(Session),
            ];
            Sync(RendererOptions, renderers);

            if (currentId is not null && TilesetIds.Contains(currentId))
            {
                SelectedTilesetId = currentId;
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void ReloadTexturePreview(bool autoSize)
    {
        _textureBitmap?.Dispose();
        _textureBitmap = null;
        _textureOffsetX = 0;
        _textureOffsetY = 0;

        if (TilesetFileService.TryResolveTexture(
                Session,
                TexturePath,
                out var bitmap,
                out var offsetX,
                out var offsetY,
                out var width,
                out var height,
                _sourceModId))
        {
            _textureBitmap = bitmap;
            _textureOffsetX = offsetX;
            _textureOffsetY = offsetY;

            if (autoSize && width > 0 && height > 0)
            {
                var prev = _loading;
                _loading = true;
                ImageWidth = width;
                ImageHeight = height;
                _loading = prev;
            }
        }
    }

    private void RebuildTiles()
    {
        var previousSelection = SelectedLocalId;
        Tiles.Clear();

        var cols = ComputeColumns();
        var rows = ComputeRows();
        var total = Math.Clamp(cols * rows, 0, 1024);
        var tw = Math.Max(1, TileWidth);
        var th = Math.Max(1, TileHeight);
        var leftMargin = Math.Max(0, LeftMargin);
        var topMargin = Math.Max(0, TopMargin);
        var hSpacing = Math.Max(0, HorizontalSpacing);
        var vSpacing = Math.Max(0, VerticalSpacing);

        for (var localId = 0; localId < total; localId++)
        {
            var col = localId % cols;
            var row = localId / cols;
            IImage? thumb = null;

            if (_textureBitmap is not null)
            {
                var sx = _textureOffsetX + leftMargin + col * (tw + hSpacing);
                var sy = _textureOffsetY + topMargin + row * (th + vSpacing);
                if (sx >= 0 && sy >= 0 &&
                    sx + tw <= _textureBitmap.PixelSize.Width &&
                    sy + th <= _textureBitmap.PixelSize.Height)
                {
                    try
                    {
                        thumb = new CroppedBitmap(_textureBitmap, new PixelRect(sx, sy, tw, th));
                    }
                    catch (Exception)
                    {
                        thumb = null;
                    }
                }
            }

            var hasData = _tileData.TryGetValue(localId, out var data) && HasCustomData(data);
            Tiles.Add(new TilesetEditorTileItem(this, localId, thumb, hasData)
            {
                IsSelected = localId == previousSelection,
            });
        }

        OnPropertyChanged(nameof(GridSummary));
    }

    private void CommitSelectedTileData()
    {
        if (_loading || _loadingTile || SelectedLocalId < 0)
        {
            return;
        }

        var data = new TileData
        {
            Terrain = string.IsNullOrWhiteSpace(TileTerrain) ? "ground" : TileTerrain.Trim(),
            Renderer = TileRenderer.Trim(),
            Random = ParseIntList(TileRandomText),
            Animation = ParseIntList(TileAnimationText),
        };

        var hasData = HasCustomData(data);
        if (hasData)
        {
            _tileData[SelectedLocalId] = data;
        }
        else
        {
            _tileData.Remove(SelectedLocalId);
        }

        var item = Tiles.FirstOrDefault(tile => tile.LocalId == SelectedLocalId);
        if (item is not null)
        {
            item.HasData = hasData;
        }

        MarkDirty();
    }

    private void OnLayoutChanged()
    {
        if (_loading) return;
        RebuildTiles();
        MarkDirty();
    }

    private void MarkDirty()
    {
        if (!_loading)
        {
            IsDirty = true;
        }
    }

    private int ComputeColumns()
    {
        var tw = Math.Max(1, TileWidth);
        var hs = Math.Max(0, HorizontalSpacing);
        return Math.Max(1, (ImageWidth - Math.Max(0, LeftMargin) - Math.Max(0, RightMargin) + hs) / (tw + hs));
    }

    private int ComputeRows()
    {
        var th = Math.Max(1, TileHeight);
        var vs = Math.Max(0, VerticalSpacing);
        return Math.Max(1, (ImageHeight - Math.Max(0, TopMargin) - Math.Max(0, BottomMargin) + vs) / (th + vs));
    }

    private static int[]? ParseIntList(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return null;
        }

        var values = new List<int>(parts.Length);
        foreach (var part in parts)
        {
            if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                values.Add(value);
            }
        }

        return values.Count > 0 ? [.. values] : null;
    }

    private static bool HasCustomData(TileData data)
    {
        var hasTerrain = !string.IsNullOrWhiteSpace(data.Terrain) &&
                         !string.Equals(data.Terrain, "ground", StringComparison.Ordinal);
        var hasRenderer = !string.IsNullOrWhiteSpace(data.Renderer);
        var hasRandom = data.Random is { Length: > 0 };
        var hasAnimation = data.Animation is { Length: > 0 };
        return hasTerrain || hasRenderer || hasRandom || hasAnimation;
    }

    private static void Sync(ObservableCollection<string> target, IReadOnlyList<string> values)
    {
        for (var i = 0; i < values.Count; i++)
        {
            if (i < target.Count)
            {
                target[i] = values[i];
            }
            else
            {
                target.Add(values[i]);
            }
        }

        while (target.Count > values.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }
}
