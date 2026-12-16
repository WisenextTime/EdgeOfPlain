using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Framework.Mods.Loading;
using EdgeOfPlain.Core.Framework.Resource;
using EdgeOfPlain.Core.Utils;
using EdgeOfPlain.Core.Utils.Toml;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Brings up the same file system, content pipeline and mod loader the client uses. The editor has no
/// access to the client's launcher (it owns the game window), so this mirrors the launcher's init order:
/// file systems, resource operators, TOML converters, then <see cref="ModLoader"/> discovery and commit.
/// </summary>
public static class EditorBootstrap
{
    private static readonly object _gate = new();
    private static bool _initialized;
    private static Exception? _failure;

    public static bool IsInitialized
    {
        get
        {
            lock (_gate)
            {
                return _initialized;
            }
        }
    }

    /// <summary>Per-user data folder, the same one the client uses (cache and logs live here).</summary>
    public static string DataDirectory { get; private set; } = string.Empty;

    /// <summary>The folder mod packages are read from; the exported layout places it next to the game.</summary>
    public static string ModDirectory { get; private set; } = string.Empty;

    public static IReadOnlyList<string> LoadedModIds { get; private set; } = [];

    /// <summary>Initializes the pipeline once. On failure the exception is kept and returned on later calls.</summary>
    public static bool TryInitialize(out Exception? failure)
    {
        lock (_gate)
        {
            if (_initialized)
            {
                failure = null;
                return true;
            }

            if (_failure is not null)
            {
                failure = _failure;
                return false;
            }

            try
            {
                InitializeCore();
                _initialized = true;
                failure = null;
                return true;
            }
            catch (Exception exception)
            {
                _failure = exception;
                failure = exception;
                return false;
            }
        }
    }

    public static void Initialize()
    {
        if (!TryInitialize(out var failure))
        {
            throw new InvalidOperationException("The editor content pipeline could not be initialized.", failure);
        }
    }

    private static void InitializeCore()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(profile))
        {
            profile = AppContext.BaseDirectory;
        }

        DataDirectory = Path.Combine(profile, "EdgeOfPlain");
        ModDirectory = ResolveModDirectory(AppContext.BaseDirectory);

        FileIO.Initialize(DataDirectory, ModDirectory);

        var assets = new ModFileSystem();
        assets.RegisterNamespace(ModFileSystem.BaseNamespace, CoreAssets.Content);
        FileIO.Mount(FileIO.Assets, assets);

        LogUtils.InitFileSystem();

        TomlynUtils.RegisterConverter(new Fixed64Converter());
        TomlynUtils.RegisterConverter(new Vector2DConverter());
        TomlynUtils.RegisterConverter(new NineSliceSerializer());
        TomlynUtils.RegisterConverter(new ColorFSerializer());

        AssetsManager.RegisterResourceOperator(TextOperatorBuilder.Build);
        AssetsManager.RegisterResourceOperator(BufferOperatorBuilder.Build);
        AssetsManager.RegisterResourceOperator(TextureAtlasOperatorBuilder.Build);
        AssetsManager.RegisterResourceOperator(MapOperatorBuilder.Build);

        ModLoader.Discover(true, []);
        ModLoader.Commit(assets);
        LoadedModIds = ModLoader.LoadedMods.Select(mod => mod.ModInfo.Id).ToArray();
    }

    /// <summary>
    /// Resolves the mod directory the way the exported game is laid out: the editor sits in
    /// <c>&lt;game&gt;/Tools/MapEditor/</c> and mods live in <c>&lt;game&gt;/Mods/</c>, exactly where the
    /// client reads them. Any other layout (for example a build output) falls back to a Mods folder
    /// next to the editor binary.
    /// </summary>
    private static string ResolveModDirectory(string baseDirectory)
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
}
