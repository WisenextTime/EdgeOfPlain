using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>User preferences that survive restarts: language, scale, chunk size, paths, and recent maps.</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    /// <summary>Language code of the interface; <see langword="null"/> means "follow the system".</summary>
    public string? Language { get; set; }

    /// <summary>Scale factor applied to the whole window content (1.0 = 100%).</summary>
    public double UiScale { get; set; } = 1;

    /// <summary>Interval in tiles between drawn chunk borders.</summary>
    public int ChunkSize { get; set; } = 32;

    /// <summary>Most recently opened map file paths (newest first).</summary>
    public List<string> RecentMaps { get; set; } = [];

    /// <summary>Optional custom directory containing mod zip packages.</summary>
    public string? ModDirectory { get; set; }

    /// <summary>Optional disk directory overlaid on top of embedded base content.</summary>
    public string? ContentOverrideDirectory { get; set; }

    /// <summary>Where preferences are stored. Tests point this at a scratch file.</summary>
    public static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "EdgeOfPlain",
        "mapEditor-settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var text = File.ReadAllText(FilePath);
                if (JsonSerializer.Deserialize<AppSettings>(text, _jsonOptions) is { } settings)
                {
                    return settings;
                }
            }
        }
        catch (Exception)
        {
            // A damaged settings file must never keep the editor from starting.
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, _jsonOptions));
        }
        catch (Exception)
        {
            // Persisting preferences is best effort; a read-only profile keeps the current session working.
        }
    }
}
