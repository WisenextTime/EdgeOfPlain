using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Mods.Loading;
using Zio;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Owns an isolated headless engine session (file system, content pipeline, and mod loader) for the
/// map editor. Mirrors the client's initialization order without creating a game window.
/// </summary>
public sealed class EditorSession : IDisposable
{
    private readonly IDisposable _logScope;
    private readonly IFileSystem? _ownedBaseAssets;

    private EditorSession(
        EngineSession engine,
        IDisposable logScope,
        string dataDirectory,
        string modDirectory,
        string? contentOverrideDirectory,
        IFileSystem? ownedBaseAssets)
    {
        Engine = engine;
        _logScope = logScope;
        DataDirectory = dataDirectory;
        ModDirectory = modDirectory;
        ContentOverrideDirectory = contentOverrideDirectory;
        _ownedBaseAssets = ownedBaseAssets;
        LoadedModIds = engine.LoadedMods.Select(mod => mod.ModInfo.Id).ToArray();
    }

    public EngineSession Engine { get; }

    public GameContent Content => Engine.Content;

    public IFileSystem Files => Engine.Files.Root;

    /// <summary>Per-user data folder, the same one the client uses (cache and logs live here).</summary>
    public string DataDirectory { get; }

    /// <summary>The folder mod packages are read from; the exported layout places it next to the game.</summary>
    public string ModDirectory { get; }

    /// <summary>Disk directory overlaid on top of embedded base assets, when active.</summary>
    public string? ContentOverrideDirectory { get; }

    public IReadOnlyList<string> LoadedModIds { get; }

    public static EditorSession Create(
        string? dataDirectory = null,
        string? modDirectory = null,
        bool loadModPackages = true,
        string? contentOverrideDirectory = null)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(profile))
        {
            profile = AppContext.BaseDirectory;
        }

        var resolvedDataDirectory = dataDirectory
            ?? Environment.GetEnvironmentVariable("EOP_EDITOR_DATA_DIR")
            ?? Path.Combine(profile, "EdgeOfPlain");
        var resolvedModDirectory = modDirectory
            ?? Environment.GetEnvironmentVariable("EOP_EDITOR_MOD_DIR")
            ?? ResolveModDirectory(AppContext.BaseDirectory);

        var resolvedContentOverride = contentOverrideDirectory
            ?? Environment.GetEnvironmentVariable("EOP_EDITOR_CONTENT_DIR");
        if (string.IsNullOrWhiteSpace(resolvedContentOverride) || !Directory.Exists(resolvedContentOverride))
        {
#if DEBUG
            resolvedContentOverride = BaseAssets.LocateDebugContentDirectory();
#else
            resolvedContentOverride = null;
#endif
        }
        else
        {
            resolvedContentOverride = Path.GetFullPath(resolvedContentOverride);
        }

        var baseAssets = BaseAssets.CreateRuntimeContent(resolvedContentOverride);
        var ownedBaseAssets = ReferenceEquals(baseAssets, BaseAssets.Content) ? null : baseAssets;

        EngineSession? engine = null;
        try
        {
            engine = EngineHost.Load(new EngineHostOptions
            {
                BaseAssets = baseAssets,
                DataDirectory = resolvedDataDirectory,
                ModDirectory = resolvedModDirectory,
                BuiltInMods = [new BaseMod()],
                SharedAssemblies = ["EdgeOfPlain.Content.Base"],
                LoadModPackages = loadModPackages,
                SkippedModIds = [],
                GameVersion = Globals.GameVersion,
            });
            var logScope = LogUtils.InitFileSystem(engine.Files.Root);

            return new EditorSession(
                engine,
                logScope,
                resolvedDataDirectory,
                resolvedModDirectory,
                resolvedContentOverride,
                ownedBaseAssets);
        }
        catch
        {
            engine?.Dispose();
            ownedBaseAssets?.Dispose();
            throw;
        }
    }

    public static bool TryCreate(
        out EditorSession? session,
        out Exception? failure,
        string? dataDirectory = null,
        string? modDirectory = null,
        string? contentOverrideDirectory = null)
    {
        try
        {
            session = Create(
                dataDirectory: dataDirectory,
                modDirectory: modDirectory,
                contentOverrideDirectory: contentOverrideDirectory);
            failure = null;
            return true;
        }
        catch (Exception exception)
        {
            session = null;
            failure = exception;
            return false;
        }
    }

    /// <summary>
    /// Resolves the mod directory the way the exported game is laid out: the editor sits in
    /// <c>&lt;game&gt;/Tools/MapEditor/</c> and mods live in <c>&lt;game&gt;/Mods/</c>, exactly where the
    /// client reads them. Any other layout (for example a build output) falls back to a Mods folder
    /// next to the editor binary.
    /// </summary>
    public static string ResolveModDirectory(string baseDirectory)
    {
        var trimmed = baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var directory = new DirectoryInfo(string.IsNullOrEmpty(trimmed) ? baseDirectory : trimmed);

        for (var current = directory; current is not null; current = current.Parent)
        {
            if (current.Name.Equals("MapEditor", StringComparison.OrdinalIgnoreCase) &&
                current.Parent?.Name.Equals("Tools", StringComparison.OrdinalIgnoreCase) == true &&
                current.Parent.Parent is { } gameRoot)
            {
                return Path.Combine(gameRoot.FullName, "Mods");
            }
        }

        return Path.Combine(baseDirectory, "Mods");
    }

    public void Dispose()
    {
        _logScope.Dispose();
        Engine.Dispose();
        _ownedBaseAssets?.Dispose();
    }
}
