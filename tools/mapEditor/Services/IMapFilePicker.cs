using System.Threading.Tasks;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Opens native pickers for the editor. Kept behind an interface so the view models
/// stay free of window/platform types and can be exercised without a running UI.
/// </summary>
public interface IMapFilePicker
{
    /// <summary>Shows the "open map" picker and returns the local path, or null when cancelled.</summary>
    Task<string?> PickMapToOpenAsync();

    /// <summary>Shows the "save map as" picker and returns the local path, or null when cancelled.</summary>
    Task<string?> PickMapToSaveAsync(string suggestedName);

    /// <summary>Shows the "export preview PNG" picker and returns the local path, or null when cancelled.</summary>
    Task<string?> PickPreviewToSaveAsync(string suggestedName, string? startDirectory = null);

    /// <summary>Shows a folder picker and returns the local path, or null when cancelled.</summary>
    Task<string?> PickFolderAsync(string title, string? startDirectory = null);

    /// <summary>Shows the "open tileset JSON" picker and returns the local path, or null when cancelled.</summary>
    Task<string?> PickTilesetToOpenAsync(string? startDirectory = null);

    /// <summary>Shows the "save tileset JSON" picker and returns the local path, or null when cancelled.</summary>
    Task<string?> PickTilesetToSaveAsync(string suggestedName, string? startDirectory = null);
}
