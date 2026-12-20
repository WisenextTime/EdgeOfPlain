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

    private readonly EditorSession? _session;
    private readonly IMapFilePicker? _filePicker;
    private readonly IUnsavedChangesPrompt? _unsavedChangesPrompt;
    private readonly AppSettings _settings;

    /// <summary>Design-time constructor; every command that needs a window degrades to a no-op.</summary>
    public MainViewModel()
    {
        _settings = new AppSettings();
    }

    public MainViewModel(
        EditorSession session,
        IMapFilePicker filePicker,
        AppSettings? settings = null,
        IUnsavedChangesPrompt? unsavedChangesPrompt = null)
    {
        _session = session;
        _filePicker = filePicker;
        _unsavedChangesPrompt = unsavedChangesPrompt;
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

    public bool HasUnsavedChanges => Editor?.IsDirty == true;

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

    [RelayCommand]
    private async Task NewMapAsync()
    {
        if (!await ConfirmCloseAsync())
        {
            return;
        }

        if (_session is null)
        {
            return;
        }

        var document = MapDocument.CreateEmpty(DefaultMapSize, DefaultMapSize);

        foreach (var id in TilesetLibrary.ListIds(_session).Take(4))
        {
            try
            {
                document.Tilesets.Add(TilesetLibrary.Load(_session, id));
            }
            catch (Exception exception)
            {
                StatusMessage = LocalizationService.Format("Status.TilesetSkipped", id, exception.Message);
            }
        }

        OpenDocument(document);
        StatusMessage = LocalizationService.Format(
            "Status.NewMap", DefaultMapSize, DefaultMapSize, document.Tilesets.Count);
    }

    [RelayCommand]
    private async Task OpenMapAsync()
    {
        if (_filePicker is null)
        {
            return;
        }

        if (!await ConfirmCloseAsync())
        {
            return;
        }

        var path = await _filePicker.PickMapToOpenAsync();
        if (path is null)
        {
            StatusMessage = LocalizationService.Get("Status.OpenCancelled");
            return;
        }

        await LoadPathAsync(path);
    }

    /// <summary>Loads a map from disk and switches to the editor. Used by the picker and by the CLI argument.</summary>
    public async Task OpenPathAsync(string path)
    {
        if (!await ConfirmCloseAsync())
        {
            return;
        }

        await LoadPathAsync(path);
    }

    /// <summary>
    /// Asks what to do with unsaved edits. Returns true when the caller may proceed (the edits were
    /// saved or discarded); false when the user cancelled or the save did not complete.
    /// </summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        if (Editor is not { IsDirty: true } editor)
        {
            return true;
        }

        if (_unsavedChangesPrompt is null)
        {
            return false;
        }

        var choice = await _unsavedChangesPrompt.AskAsync(editor.FileName, UiScale);
        switch (choice)
        {
            case UnsavedChangesChoice.Discard:
                return true;

            case UnsavedChangesChoice.Save:
                try
                {
                    await editor.SaveCommand.ExecuteAsync(null);
                }
                catch (Exception exception)
                {
                    StatusMessage = LocalizationService.Format("Status.SaveFailed", exception.Message);
                    return false;
                }

                if (editor.IsDirty)
                {
                    // Save As was cancelled or failed; the map has to stay open.
                    StatusMessage = LocalizationService.Get("Status.SaveCancelled");
                    return false;
                }

                return true;

            default:
                return false;
        }
    }

    private async Task LoadPathAsync(string path)
    {
        await Task.CompletedTask;

        if (_session is null)
        {
            return;
        }

        try
        {
            var document = MapFileService.Load(_session, path);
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
    private async Task CloseMapAsync()
    {
        if (Editor is null)
        {
            return;
        }

        if (!await ConfirmCloseAsync())
        {
            return;
        }

        Editor = null;
        StatusMessage = LocalizationService.Get("Status.Closed");
    }

    [RelayCommand]
    private void Exit()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Going through the window makes Exit follow the same unsaved-changes path as the close button.
            if (desktop.MainWindow is { } window)
            {
                window.Close();
            }
            else
            {
                desktop.Shutdown();
            }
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
        if (Editor is not null)
        {
            Editor.UiScale = value;
        }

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
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(WindowTitle));
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MapEditorViewModel.IsDirty))
        {
            OnPropertyChanged(nameof(HasUnsavedChanges));
        }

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

        Editor = new MapEditorViewModel(_session!, document, _filePicker)
        {
            UiScale = UiScale,
        };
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
