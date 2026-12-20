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
        Patterns = ["*.toml"],
        MimeTypes = ["application/toml", "text/plain"],
    };

    public async Task<string?> PickMapToOpenAsync()
    {
        if (!topLevel.StorageProvider.CanOpen)
        {
            return null;
        }

        var startDirectory = MapFileService.FindContentRoot(
            Path.Combine(MapFileService.LocateRepositoryContentRoot() ?? ".", "Map", "placeholder.toml"));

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
                SuggestedFileName = suggestedName.EndsWith(".toml", System.StringComparison.OrdinalIgnoreCase)
                    ? suggestedName
                    : $"{suggestedName}.toml",
                DefaultExtension = "toml",
                FileTypeChoices = [CreateMapFileType()],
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
