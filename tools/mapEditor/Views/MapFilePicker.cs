using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.Views;

public sealed class MapFilePicker(TopLevel topLevel) : IMapFilePicker
{
    private static FilePickerFileType CreateMapFileType() => new(LocalizationService.Get("Dialog.MapFileType"))
    {
        Patterns = ["*.json", "*.jsonc"],
        MimeTypes = ["application/json", "text/plain"],
    };

    private static FilePickerFileType CreatePngFileType() => new(LocalizationService.Get("Dialog.PngFileType"))
    {
        Patterns = ["*.png"],
        MimeTypes = ["image/png"],
    };

    private static FilePickerFileType CreateTilesetFileType() => new(LocalizationService.Get("Dialog.TilesetFileType"))
    {
        Patterns = ["*.json", "*.jsonc"],
        MimeTypes = ["application/json", "text/plain"],
    };

    public async Task<string?> PickMapToOpenAsync()
    {
        if (!topLevel.StorageProvider.CanOpen)
        {
            return null;
        }

        var startDirectory = MapFileService.FindContentRoot(
            Path.Combine(MapFileService.LocateRepositoryContentRoot() ?? ".", "Map", "placeholder.json"));

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = LocalizationService.Get("Dialog.OpenTitle"),
                AllowMultiple = false,
                FileTypeFilter = [CreateMapFileType()],
                SuggestedStartLocation = await TryGetFolderAsync(startDirectory),
            });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickMapToSaveAsync(string suggestedName)
    {
        if (!topLevel.StorageProvider.CanSave)
        {
            return null;
        }

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions
            {
                Title = LocalizationService.Get("Dialog.SaveTitle"),
                SuggestedFileName = suggestedName.EndsWith(".json", System.StringComparison.OrdinalIgnoreCase)
                    ? suggestedName
                    : $"{suggestedName}.json",
                DefaultExtension = "json",
                FileTypeChoices = [CreateMapFileType()],
                ShowOverwritePrompt = true,
            });

        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickPreviewToSaveAsync(string suggestedName, string? startDirectory = null)
    {
        if (!topLevel.StorageProvider.CanSave)
        {
            return null;
        }

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions
            {
                Title = LocalizationService.Get("Dialog.ExportTitle"),
                SuggestedFileName = suggestedName.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)
                    ? suggestedName
                    : $"{suggestedName}.png",
                DefaultExtension = "png",
                FileTypeChoices = [CreatePngFileType()],
                SuggestedStartLocation = await TryGetFolderAsync(startDirectory),
                ShowOverwritePrompt = true,
            });

        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickFolderAsync(string title, string? startDirectory = null)
    {
        if (!topLevel.StorageProvider.CanPickFolder)
        {
            return null;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                SuggestedStartLocation = await TryGetFolderAsync(startDirectory),
            });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickTilesetToOpenAsync(string? startDirectory = null)
    {
        if (!topLevel.StorageProvider.CanOpen)
        {
            return null;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = LocalizationService.Get("Tileset.OpenTitle"),
                AllowMultiple = false,
                FileTypeFilter = [CreateTilesetFileType()],
                SuggestedStartLocation = await TryGetFolderAsync(startDirectory),
            });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickTilesetToSaveAsync(string suggestedName, string? startDirectory = null)
    {
        if (!topLevel.StorageProvider.CanSave)
        {
            return null;
        }

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions
            {
                Title = LocalizationService.Get("Tileset.SaveTitle"),
                SuggestedFileName = suggestedName.EndsWith(".json", System.StringComparison.OrdinalIgnoreCase)
                    ? suggestedName
                    : $"{suggestedName}.json",
                DefaultExtension = "json",
                FileTypeChoices = [CreateTilesetFileType()],
                SuggestedStartLocation = await TryGetFolderAsync(startDirectory),
                ShowOverwritePrompt = true,
            });

        return file?.TryGetLocalPath();
    }

    private async Task<IStorageFolder?> TryGetFolderAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return null;
        }

        try
        {
            return await topLevel.StorageProvider.TryGetFolderFromPathAsync(path);
        }
        catch (System.Exception)
        {
            return null;
        }
    }
}
