using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EdgeOfPlain.Core;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Mods;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Core.Mods.Loading;

public static class ModLoader
{
	private static readonly List<ModPackage> _packages = [];
	private static readonly List<(Mod Mod, ModPackage Package)> _discovered = [];
	private static readonly List<ModAssemblyLoadContext> _contexts = [];
	private static readonly Dictionary<string, ModAssemblyLoadContext> _contextsById = new(StringComparer.Ordinal);
	private static readonly ModAssemblyRegistry _assemblyProviders = new();
	private static bool _discoveryStarted;
	private static bool _committed;

	private static UPath CacheRoot => FileIO.Data / "Cache";

	public static IReadOnlyList<ModPackage> Packages => _packages;

	public static IReadOnlyList<Mod> DiscoveredMods => [.. _discovered.Select(entry => entry.Mod)];

	public static IReadOnlyList<Mod> LoadedMods { get; private set; } = [];

	public static bool IsLoaded { get; private set; }

	public static void Discover(bool loadPackages = true, IReadOnlyCollection<string>? skippedMods = null)
	{
		if (_discoveryStarted)
			throw new InvalidOperationException(BundlersManager.GetMessage("error-mod-discovery-already-run"));
		Globals.ModChecksum = null;
		_discoveryStarted = true;

		if (!loadPackages)
		{
			LogUtils.Logger(typeof(ModLoader)).LogWarning(
				"{Warning}", BundlersManager.GetMessage("warning-mod-package-loading-disabled"));
			return;
		}

		var fileSystem = FileIO.Root;
		if (!fileSystem.DirectoryExists(FileIO.Mods))
		{
			LogUtils.Logger(typeof(ModLoader)).LogWarning(
				"{Warning}", BundlersManager.GetMessage("warning-mod-directory-missing"));
			return;
		}

		var skipped = skippedMods is null
			? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
			: new HashSet<string>(skippedMods, StringComparer.OrdinalIgnoreCase);

		var archives = fileSystem.EnumerateFiles(FileIO.Mods, "*", SearchOption.TopDirectoryOnly)
			.Where(path => string.Equals(path.GetExtensionWithDot(), ".zip", StringComparison.OrdinalIgnoreCase))
			.OrderBy(path => path.FullName, StringComparer.Ordinal)
			.ToArray();

		var discovered = new List<(ModPackage Package, ModInfo Info)>(archives.Length);

		foreach (var archive in archives)
		{
			(ModPackage Package, ModInfo Info) entry;
			try
			{
				entry = OpenPackage(archive);
			}
			catch(Exception e) when (e is not ModLoadException)
			{
				var message = BundlersManager.GetMessage("error-mod-open-package-failed",
					("path", archive.FullName), ("error", e.Message));
				LogUtils.Logger(typeof(ModLoader)).LogError(
					"{Error}\n{Exception}", message, e.ToString());

				throw new ModLoadException(null, ModLoadPhase.Discovery, archive.FullName,
					message, e);
			}

			if (skipped.Contains(entry.Info.Id))
			{
				LogUtils.Logger(typeof(ModLoader)).LogInformation(
					"Mod package '{PackageModId}' is skipped by the command line.", entry.Info.Id);
				entry.Package.Dispose();
				continue;
			}

			discovered.Add(entry);
		}

		foreach (var entry in ModLoadOrder.OrderInfos(discovered, static entry => entry.Info))
		{
			try
			{
				LoadPackage(entry.Package, entry.Info);
			}
			catch(Exception e) when (e is not ModLoadException)
			{
				var message = BundlersManager.GetMessage("error-mod-load-package-failed",
					("file", Path.GetFileName(entry.Package.ZipPath)), ("mod", entry.Info.Id),
					("error", e.Message));
				LogUtils.Logger(typeof(ModLoader)).LogError(
					"{Error}\n{Exception}", message, e.ToString());

				throw new ModLoadException(entry.Info.Id, ModLoadPhase.Discovery, entry.Package.ZipPath,
					message, e);
			}
		}

		LogUtils.Logger(typeof(ModLoader)).LogInformation(
			"Discovered {Count} mod package(s).", _packages.Count);
	}

	public static void Commit(ModFileSystem assets)
	{
		ArgumentNullException.ThrowIfNull(assets);
		if (_committed)
			throw new InvalidOperationException(BundlersManager.GetMessage("error-mod-already-committed"));
		Globals.ModChecksum = null;
		_committed = true;

		var rejected = ModAssetMounter.MountAll(assets, _packages);
		if (rejected.Count > 0)
			throw new ModLoadException(rejected.Count == 1 ? rejected[0] : null, ModLoadPhase.Commit, null,
				BundlersManager.GetMessage("error-mod-mount-assets-failed",
					("count", rejected.Count), ("mods", string.Join(", ", rejected))));

		LoadRegistered();

		ModAssetMounter.Seal(assets);
		Globals.ModChecksum = ModChecksum.Compute(ChecksumMods(), _packages);
	}

	internal static void LoadRegistered()
	{
		if (IsLoaded)
			throw new InvalidOperationException(BundlersManager.GetMessage("error-mod-already-loaded"));
		IsLoaded = true;

		ModRegistry.Freeze();
		var order = ModLoadOrder.Resolve(ModRegistry.RegisteredMods);
		LoadedMods = ModInitializer.Initialize(order);
		ContentSerializer.ResetOptions();
		BundlersLoader.Register();
		ModResourceLoader.LoadAll(LoadedMods);
		BundlersManager.LoadAll();
		ContentStore.Seal();
		BlueprintManager.Seal();
		CommandRegistry.Seal();
		SystemRegistry.Seal();
		IconManager.Seal();
		if (FileIO.TryGetMounted(FileIO.Assets, out var mounted) && mounted is ModFileSystem)
			Globals.ModChecksum = ModChecksum.Compute(ChecksumMods(), []);

		LogUtils.Logger(typeof(ModLoader)).LogInformation(
			"All mods finished loading: {Loaded} mod(s) loaded; load order: {Order}.",
			LoadedMods.Count, string.Join(" → ", order.Select(mod => mod.ModInfo.Id)));
	}

	private static (ModPackage Package, ModInfo Info) OpenPackage(UPath sourcePath)
	{
		if (!FileIO.Root.TryGetPhysicalPath(sourcePath, out var zipPath))
			throw new InvalidOperationException(
				BundlersManager.GetMessage("error-mod-path-not-physical", ("path", $"{sourcePath}")));

		ModPackage? package = null;

		try
		{
			package = ModPackage.Open(zipPath);
			var info = package.Info
			           ?? throw new InvalidDataException(BundlersManager.GetMessage(
				              "error-mod-package-manifest-missing",
				              ("file", Path.GetFileName(zipPath)), ("manifest", ModPackage.ManifestName)));

			return (package, info);
		}
		catch
		{
			package?.Dispose();
			throw;
		}
	}

	private static void LoadPackage(ModPackage package, ModInfo info)
	{
		var contextCount = _contexts.Count;

		try
		{
			var mods = CreateEntryPoints(package, info, out var context);
			RegisterMods(package, mods, info);
			if (context is not null) _contextsById[context.ModId] = context;
			_packages.Add(package);

			LogUtils.Logger(typeof(ModLoader)).LogInformation(
				"Mod package '{FileName}' loaded as '{ModId}'.", Path.GetFileName(package.ZipPath), info.Id);
		}
		catch
		{
			DiscardContexts(contextCount);
			package.Dispose();
			throw;
		}
	}

	private static IReadOnlyList<Mod> CreateEntryPoints(
		ModPackage package,
		ModInfo info,
		out ModAssemblyLoadContext? context)
	{
		context = null;

		var directory = ModExtractor.Extract(package, FileIO.Root, CacheRoot);
		if (directory is null) return [new Mod()];

		var providers = new List<ModAssemblyLoadContext>();
		if (info.Dependence is { } dependence)
		{
			foreach (var required in dependence)
			{
				if (string.IsNullOrEmpty(required.Id)) continue;
				if (_contextsById.TryGetValue(required.Id, out var provider)) providers.Add(provider);
			}
		}

		var mods = ModEntryPoints.Create(
			package.ModId, directory, providers, _assemblyProviders, _contexts,
			out var hasManagedAssemblies, out context);

		if (hasManagedAssemblies && mods.Count == 0)
			throw new InvalidDataException(
				BundlersManager.GetMessage("error-mod-managed-entry-missing",
					("file", Path.GetFileName(package.ZipPath)), ("entry", nameof(Mod))));

		return mods.Count == 0 ? [new Mod()] : mods;
	}

	private static void RegisterMods(ModPackage package, IReadOnlyList<Mod> mods, ModInfo info)
	{
		var registered = new List<Mod>(mods.Count);
		try
		{
			foreach (var mod in mods)
			{
				ModRegistry.Register(mod, info);
				registered.Add(mod);
			}
		}
		catch
		{
			foreach (var mod in registered) ModRegistry.Unregister(mod);
			throw;
		}

		foreach (var mod in registered) _discovered.Add((mod, package));
	}

	private static IReadOnlyList<Mod> ChecksumMods()
	{
		if (_discovered.Count == 0) return LoadedMods;

		var assetOnly = _discovered.Where(entry => !entry.Package.ContributesToChecksum)
			.Select(entry => entry.Mod)
			.ToHashSet();

		return [.. LoadedMods.Where(mod => !assetOnly.Contains(mod))];
	}

	private static void DiscardContexts(int keepCount)
	{
		while (_contexts.Count > keepCount)
		{
			var context = _contexts[^1];
			_contexts.RemoveAt(_contexts.Count - 1);
			_contextsById.Remove(context.ModId);
			_assemblyProviders.Remove(context);
			context.Unload();
		}
	}
}
