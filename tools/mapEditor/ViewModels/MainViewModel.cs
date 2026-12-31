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
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;
using EdgeOfPlain.MapEditor.Views;

namespace EdgeOfPlain.MapEditor.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private const int MaxRecentMaps = 8;
    private const int DefaultMapSize = 32;

    private EditorSession? _session;
    private readonly IMapFilePicker? _filePicker;
    private readonly IUnsavedChangesPrompt? _unsavedChangesPrompt;
    private readonly AppSettings _settings;
    private TilesetEditorWindow? _tilesetWindow;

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

        UiScale = UiScaleService.Clamp(_settings.UiScale);
        UiTransform = new ImmutableTransform(Matrix.CreateScale(UiScale, UiScale));
        UiScaleService.Apply(UiScale);
        ChunkSize = Math.Clamp(_settings.ChunkSize, TileCanvas.MinChunkSize, TileCanvas.MaxChunkSize);
        LoadRecentMapsFromSettings();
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
    public partial ITransform UiTransform { get; set; } = new ImmutableTransform(Matrix.Identity);

    [ObservableProperty]
    public partial int ChunkSize { get; set; } = TileCanvas.DefaultChunkSize;

    public bool IsEditorOpen => Editor is not null;

    public bool IsStartPageOpen => Editor is null;

    public bool HasUnsavedChanges => Editor?.IsDirty == true;

    public string WindowTitle => Editor is null
        ? LocalizationService.Get("App.Name")
        : LocalizationService.Format(
            "Window.Title",
            $"{Editor.FileName}{(Editor.IsDirty ? " *" : string.Empty)}",
            LocalizationService.Get("App.Name"));

    public string VersionLabel { get; } = BuildVersionLabel();

    public string PlatformLabel { get; } = BuildPlatformLabel();

    public EditorSession? Session => _session;

    public void DisposeSession()
    {
        _tilesetWindow?.Close();
        _tilesetWindow = null;
        _session?.Dispose();
        _session = null;
    }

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

        var width = DefaultMapSize;
        var height = DefaultMapSize;
        if (GetOwnerWindow() is { } owner)
        {
            var dialog = new MapSizeDialog(LocalizationService.Get("Dialog.NewMapTitle"), width, height, UiScale);
            await dialog.ShowDialog(owner);
            if (dialog.Result is not { } size)
            {
                return;
            }

            (width, height) = size;
        }

        var document = MapDocument.CreateEmpty(width, height);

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
            "Status.NewMap", width, height, document.Tilesets.Count);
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
                    if (editor.LastSaveError is null)
                    {
                        // Save As was cancelled; the map has to stay open.
                        StatusMessage = LocalizationService.Get("Status.SaveCancelled");
                    }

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
    private Task ExportPreview() => Editor?.ExportPreviewCommand.ExecuteAsync(null) ?? Task.CompletedTask;

    [RelayCommand]
    private void Undo()
    {
        if (Editor?.UndoCommand.CanExecute(null) == true)
        {
            Editor.UndoCommand.Execute(null);
        }
    }

    [RelayCommand]
    private void Redo()
    {
        if (Editor?.RedoCommand.CanExecute(null) == true)
        {
            Editor.RedoCommand.Execute(null);
        }
    }

    [RelayCommand]
    private void FillSelected() => Editor?.FillSelectedCommand.Execute(null);

    [RelayCommand]
    private void ClearAll() => Editor?.ClearAllCommand.Execute(null);

    [RelayCommand]
    private async Task ResizeMapAsync()
    {
        if (Editor is not { } editor || GetOwnerWindow() is not { } owner)
        {
            return;
        }

        var dialog = new MapSizeDialog(
            LocalizationService.Get("Dialog.ResizeTitle"),
            editor.Document.Width,
            editor.Document.Height,
            UiScale);
        await dialog.ShowDialog(owner);
        if (dialog.Result is { } size)
        {
            editor.ResizeMap(size.Width, size.Height);
        }
    }

    [RelayCommand]
    private void OpenTilesetEditor()
    {
        if (_session is null || _filePicker is null)
        {
            return;
        }

        if (_tilesetWindow is { } existing)
        {
            existing.Activate();
            return;
        }

        var viewModel = new TilesetEditorViewModel(() => _session!, TryReloadContent, _filePicker, UiScale);
        var window = new TilesetEditorWindow(viewModel);
        window.Closed += (_, _) => _tilesetWindow = null;
        _tilesetWindow = window;

        if (GetOwnerWindow() is { } owner)
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }
    }

    [RelayCommand]
    private async Task SetContentRootAsync()
    {
        if (_filePicker is null || _session is null)
        {
            return;
        }

        var folder = await _filePicker.PickFolderAsync(
            LocalizationService.Get("Dialog.ContentRootTitle"),
            _session.ContentOverrideDirectory);
        if (folder is null)
        {
            return;
        }

        if (TryReloadSession(_session.ModDirectory, folder))
        {
            _settings.ContentOverrideDirectory = folder;
            _settings.Save();
        }
    }

    [RelayCommand]
    private async Task SetModDirectoryAsync()
    {
        if (_filePicker is null || _session is null)
        {
            return;
        }

        var folder = await _filePicker.PickFolderAsync(
            LocalizationService.Get("Dialog.ModDirectoryTitle"),
            _session.ModDirectory);
        if (folder is null)
        {
            return;
        }

        if (TryReloadSession(folder, _session.ContentOverrideDirectory))
        {
            _settings.ModDirectory = folder;
            _settings.Save();
        }
    }

    [RelayCommand]
    private void ReloadContent() => TryReloadContent();

    public bool TryReloadContent()
    {
        if (_session is null)
        {
            return false;
        }

        return TryReloadSession(_session.ModDirectory, _session.ContentOverrideDirectory);
    }

    public bool TryReloadSession(string? modDirectory, string? contentOverrideDirectory)
    {
        if (_session is null)
        {
            return false;
        }

        var previous = _session;
        try
        {
            var next = EditorSession.Create(
                dataDirectory: previous.DataDirectory,
                modDirectory: modDirectory,
                contentOverrideDirectory: contentOverrideDirectory);

            _session = next;
            Editor?.ReloadFromSession(next);
            previous.Dispose();
            StatusMessage = LocalizationService.Format(
                "Status.Reloaded",
                next.LoadedModIds.Count,
                TilesetLibrary.ListIds(next).Count);
            return true;
        }
        catch (Exception exception)
        {
            StatusMessage = LocalizationService.Format("Status.ReloadFailed", exception.Message);
            return false;
        }
    }

    private static Window? GetOwnerWindow()
        => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null;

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

    [RelayCommand]
    private async Task OpenSettingsAsync()
    {
        if (GetOwnerWindow() is not { } owner)
        {
            return;
        }

        var dialog = new SettingsDialog(LocalizationService.CurrentCode, UiScale, ChunkSize);
        await dialog.ShowDialog(owner);
        if (dialog.Result is { } result)
        {
            ApplySettings(result.LanguageCode, result.UiScale, result.ChunkSize);
        }
    }

    /// <summary>Applies and persists user preferences (language, interface scale, and chunk size).</summary>
    public void ApplySettings(string? languageCode, double uiScale, int chunkSize)
    {
        var clampedScale = UiScaleService.Clamp(uiScale);
        UiScale = clampedScale;
        _settings.UiScale = clampedScale;

        var clampedChunk = Math.Clamp(chunkSize, TileCanvas.MinChunkSize, TileCanvas.MaxChunkSize);
        ChunkSize = clampedChunk;
        _settings.ChunkSize = clampedChunk;

        if (!string.IsNullOrWhiteSpace(languageCode))
        {
            LocalizationService.SetLanguage(languageCode);
            _settings.Language = LocalizationService.CurrentCode;
            RefreshLocalization();
        }

        _settings.Save();
        StatusMessage = LocalizationService.Get("Status.SettingsSaved");
    }

    [RelayCommand]
    private void ClearRecentMaps()
    {
        RecentMaps.Clear();
        HasRecentMaps = false;
        _settings.RecentMaps.Clear();
        _settings.Save();
    }

    /// <summary>Re-reads every translated string after the interface language changed.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(WindowTitle));
        Editor?.RefreshLocalization();
    }

    partial void OnUiScaleChanged(double value)
    {
        // A fresh transform instance is what makes LayoutTransformControl measure the content again.
        UiTransform = new ImmutableTransform(Matrix.CreateScale(value, value));
        UiScaleService.Apply(value);
        if (Editor is not null)
        {
            Editor.UiScale = value;
        }

        _tilesetWindow?.UpdateUiScale(value);
    }

    partial void OnChunkSizeChanged(int value)
    {
        var clamped = Math.Clamp(value, TileCanvas.MinChunkSize, TileCanvas.MaxChunkSize);
        if (clamped != value)
        {
            ChunkSize = clamped;
            return;
        }

        if (Editor is not null && Editor.ChunkSize != clamped)
        {
            Editor.ChunkSize = clamped;
        }
    }

    partial void OnEditorChanged(MapEditorViewModel? value)
    {
        if (value is not null)
        {
            value.PropertyChanged += OnEditorPropertyChanged;
            value.Saved += OnEditorSaved;
            value.SaveFailed += OnEditorSaveFailed;
            value.StatusChanged += OnEditorStatusChanged;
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

        if (e.PropertyName == nameof(MapEditorViewModel.ChunkSize) && Editor is not null)
        {
            var next = Math.Clamp(Editor.ChunkSize, TileCanvas.MinChunkSize, TileCanvas.MaxChunkSize);
            if (ChunkSize != next)
            {
                ChunkSize = next;
            }

            if (_settings.ChunkSize != next)
            {
                _settings.ChunkSize = next;
                _settings.Save();
            }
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

    private void OnEditorSaveFailed(object? sender, Exception exception)
    {
        StatusMessage = LocalizationService.Format("Status.SaveFailed", exception.Message);
    }

    private void OnEditorStatusChanged(object? sender, string message)
    {
        StatusMessage = message;
    }

    private void OpenDocument(MapDocument document)
    {
        if (Editor is not null)
        {
            Editor.PropertyChanged -= OnEditorPropertyChanged;
            Editor.Saved -= OnEditorSaved;
            Editor.SaveFailed -= OnEditorSaveFailed;
            Editor.StatusChanged -= OnEditorStatusChanged;
        }

        Editor = new MapEditorViewModel(_session!, document, _filePicker)
        {
            UiScale = UiScale,
            ChunkSize = ChunkSize,
        };
    }

    private void LoadRecentMapsFromSettings()
    {
        if (_settings.RecentMaps is not { Count: > 0 } saved)
        {
            return;
        }

        foreach (var path in saved)
        {
            if (RecentMaps.Count >= MaxRecentMaps)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                continue;
            }

            var fullPath = Path.GetFullPath(path);
            if (RecentMaps.Any(entry => string.Equals(entry.FilePath, fullPath, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            RecentMaps.Add(new RecentMapEntry(fullPath, () => OpenPathAsync(fullPath)));
        }

        HasRecentMaps = RecentMaps.Count > 0;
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
        _settings.RecentMaps = RecentMaps.Select(entry => entry.FilePath).ToList();
        _settings.Save();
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
