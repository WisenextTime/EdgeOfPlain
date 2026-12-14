using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private const int MaxRecentMaps = 8;
    private const int DefaultMapSize = 32;
    private const double MinUiScale = 0.8;
    private const double MaxUiScale = 1.5;

    private readonly IMapFilePicker? _filePicker;
    private readonly AppSettings _settings;

    /// <summary>Design-time constructor; every command that needs a window degrades to a no-op.</summary>
    public MainViewModel()
    {
        _settings = new AppSettings();
    }

    public MainViewModel(IMapFilePicker filePicker, AppSettings? settings = null)
    {
        _filePicker = filePicker;
        _settings = settings ?? AppSettings.Load();

        UiScale = ClampUiScale(_settings.UiScale);
        UiTransform = new ScaleTransform(UiScale, UiScale);
    }

    public ObservableCollection<RecentMapEntry> RecentMaps { get; } = [];

    [ObservableProperty]
    public partial MapEditorViewModel? Editor { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = LocalizationService.Get("Status.Ready");

    [ObservableProperty]
    public partial bool HasRecentMaps { get; set; }

    /// <summary>Scale of the whole window content; the transform instance is replaced so layout reruns.</summary>
    [ObservableProperty]
    public partial double UiScale { get; set; } = 1;

    [ObservableProperty]
    public partial ITransform UiTransform { get; set; } = new ScaleTransform(1, 1);

    public bool IsEditorOpen => Editor is not null;

    public bool IsStartPageOpen => Editor is null;

    public string WindowTitle => Editor is null
        ? LocalizationService.Get("App.Name")
        : LocalizationService.Format(
            "Window.Title",
            $"{Editor.FileName}{(Editor.IsDirty ? " *" : string.Empty)}",
            LocalizationService.Get("App.Name"));

    public bool IsLanguageEn => LocalizationService.CurrentCode == "en";

    public bool IsLanguageZh => LocalizationService.CurrentCode == "zh-Hans";

    public bool IsUiScale80 => IsScaleAt(0.8);

    public bool IsUiScale90 => IsScaleAt(0.9);

    public bool IsUiScale100 => IsScaleAt(1);

    public bool IsUiScale110 => IsScaleAt(1.1);

    public bool IsUiScale125 => IsScaleAt(1.25);

    public bool IsUiScale150 => IsScaleAt(1.5);

    public string VersionLabel { get; } = BuildVersionLabel();

    public string PlatformLabel { get; } = BuildPlatformLabel();

    public static string? ContentRootHint { get; private set; }

    [RelayCommand]
    private void NewMap()
    {
        var document = MapDocument.CreateEmpty(DefaultMapSize, DefaultMapSize);
        var root = LocateContentRoot();

        if (root is not null)
        {
            foreach (var id in TilesetLibrary.ListIds(root).Take(4))
            {
                try
                {
                    document.Tilesets.Add(TilesetLibrary.Load(root, id));
                }
                catch (Exception exception)
                {
                    StatusMessage = LocalizationService.Format("Status.TilesetSkipped", id, exception.Message);
                }
            }
        }

        OpenDocument(document);
        StatusMessage = root is null
            ? LocalizationService.Format("Status.NewMapNoContent", DefaultMapSize, DefaultMapSize)
            : LocalizationService.Format("Status.NewMap", DefaultMapSize, DefaultMapSize, document.Tilesets.Count);
    }

    [RelayCommand]
    private async Task OpenMapAsync()
    {
        if (_filePicker is null)
        {
            return;
        }

        var path = await _filePicker.PickMapToOpenAsync();
        if (path is null)
        {
            StatusMessage = LocalizationService.Get("Status.OpenCancelled");
            return;
        }

        await OpenPathAsync(path);
    }

    /// <summary>Loads a map from disk and switches to the editor. Used by the picker and by the CLI argument.</summary>
    public async Task OpenPathAsync(string path)
    {
        await Task.CompletedTask;

        try
        {
            var document = MapFileService.Load(path);
            OpenDocument(document);
            AddRecentMap(path);
            StatusMessage = LocalizationService.Format(
                "Status.Opened",
                Path.GetFileName(path),
                document.Width,
                document.Height,
                document.Tilesets.Count);
        }
        catch (Exception exception)
        {
            StatusMessage = LocalizationService.Format("Status.OpenFailed", Path.GetFileName(path), exception.Message);
        }
    }

    [RelayCommand]
    private Task Save() => Editor?.SaveCommand.ExecuteAsync(null) ?? Task.CompletedTask;

    [RelayCommand]
    private Task SaveAs() => Editor?.SaveAsCommand.ExecuteAsync(null) ?? Task.CompletedTask;

    [RelayCommand]
    private void CloseMap()
    {
        if (Editor is null)
        {
            return;
        }

        if (Editor.IsDirty)
        {
            StatusMessage = LocalizationService.Get("Status.UnsavedClose");
            return;
        }

        Editor = null;
        StatusMessage = LocalizationService.Get("Status.Closed");
    }

    [RelayCommand]
    private void Exit()
    {
        if (Editor?.IsDirty == true)
        {
            StatusMessage = LocalizationService.Get("Status.UnsavedExit");
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    [RelayCommand]
    private void About()
    {
        StatusMessage = LocalizationService.Format(
            "Status.About",
            LocalizationService.Get("App.Name"),
            VersionLabel,
            PlatformLabel);
    }

    /// <summary>Applies one of the fixed interface scales offered by the View menu.</summary>
    [RelayCommand]
    private void SetUiScale(string? value)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var requested))
        {
            return;
        }

        var scale = ClampUiScale(requested);
        if (Math.Abs(scale - UiScale) < 0.0001)
        {
            return;
        }

        UiScale = scale;
        _settings.UiScale = scale;
        _settings.Save();
        StatusMessage = LocalizationService.Format("Status.UiScaleChanged", $"{Math.Round(scale * 100):0}%");
    }

    [RelayCommand]
    private void SetLanguage(string? code)
    {
        LocalizationService.SetLanguage(code);
        _settings.Language = LocalizationService.CurrentCode;
        _settings.Save();
        RefreshLocalization();
        StatusMessage = LocalizationService.Format(
            "Status.LanguageChanged",
            LocalizationService.NativeName(LocalizationService.CurrentCode));
    }

    /// <summary>Re-reads every translated string after the interface language changed.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(IsLanguageEn));
        OnPropertyChanged(nameof(IsLanguageZh));
        Editor?.RefreshLocalization();
    }

    partial void OnUiScaleChanged(double value)
    {
        // A fresh transform instance is what makes LayoutTransformControl measure the content again.
        UiTransform = new ScaleTransform(value, value);
        OnPropertyChanged(nameof(IsUiScale80));
        OnPropertyChanged(nameof(IsUiScale90));
        OnPropertyChanged(nameof(IsUiScale100));
        OnPropertyChanged(nameof(IsUiScale110));
        OnPropertyChanged(nameof(IsUiScale125));
        OnPropertyChanged(nameof(IsUiScale150));
    }

    private static double ClampUiScale(double value)
        => double.IsFinite(value) ? Math.Clamp(value, MinUiScale, MaxUiScale) : 1;

    private bool IsScaleAt(double scale) => Math.Abs(UiScale - scale) < 0.0001;

    partial void OnEditorChanged(MapEditorViewModel? value)
    {
        if (value is not null)
        {
            value.PropertyChanged += OnEditorPropertyChanged;
            value.Saved += OnEditorSaved;
        }

        OnPropertyChanged(nameof(IsEditorOpen));
        OnPropertyChanged(nameof(IsStartPageOpen));
        OnPropertyChanged(nameof(WindowTitle));
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MapEditorViewModel.IsDirty) or nameof(MapEditorViewModel.FileName))
        {
            OnPropertyChanged(nameof(WindowTitle));
        }
    }

    private void OnEditorSaved(object? sender, EventArgs e)
    {
        if (Editor?.Document.FilePath is { } path)
        {
            AddRecentMap(path);
        }

        StatusMessage = LocalizationService.Format("Status.Saved", Editor?.FileName);
    }

    private void OpenDocument(MapDocument document)
    {
        if (Editor is not null)
        {
            Editor.PropertyChanged -= OnEditorPropertyChanged;
            Editor.Saved -= OnEditorSaved;
        }

        Editor = new MapEditorViewModel(document, _filePicker);
    }

    private void AddRecentMap(string path)
    {
        for (var i = RecentMaps.Count - 1; i >= 0; i--)
        {
            if (string.Equals(RecentMaps[i].FilePath, path, StringComparison.OrdinalIgnoreCase))
            {
                RecentMaps.RemoveAt(i);
            }
        }

        RecentMaps.Insert(0, new RecentMapEntry(path, () => OpenPathAsync(path)));

        while (RecentMaps.Count > MaxRecentMaps)
        {
            RecentMaps.RemoveAt(RecentMaps.Count - 1);
        }

        HasRecentMaps = RecentMaps.Count > 0;
    }

    private static string? LocateContentRoot()
    {
        ContentRootHint = MapFileService.LocateRepositoryContentRoot();
        return ContentRootHint;
    }

    private static string BuildVersionLabel()
    {
        var informational = typeof(MainViewModel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (string.IsNullOrWhiteSpace(informational))
        {
            return "v0.0.0";
        }

        // CI appends the commit sha after '+'; the editor only needs the version itself.
        var plus = informational.IndexOf('+');
        return $"v{(plus > 0 ? informational[..plus] : informational)}";
    }

    private static string BuildPlatformLabel()
    {
        var os = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "Windows"
            : RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? "Linux"
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "macOS"
            : RuntimeInformation.OSDescription;

        return $"{os} · .NET {Environment.Version.Major}.{Environment.Version.Minor}";
    }
}
