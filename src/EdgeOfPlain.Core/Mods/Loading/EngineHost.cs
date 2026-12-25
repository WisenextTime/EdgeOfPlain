using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Maps;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Core.Mods.Loading;

public sealed class EngineHostOptions
{
	public IFileSystem? BaseAssets { get; init; }

	public IReadOnlyDictionary<string, IFileSystem>? AdditionalNamespaces { get; init; }

	public string? DataDirectory { get; init; }

	public string? ModDirectory { get; init; }

	public string BaseNamespace { get; init; } = ModFileSystem.BaseNamespace;

	public IReadOnlyList<Mod> BuiltInMods { get; init; } = [];

	public IReadOnlyCollection<string>? SharedAssemblies { get; init; }

	public string? PrimaryModId { get; init; } = ModFileSystem.BaseNamespace;

	public bool LoadModPackages { get; init; } = true;

	public bool StrictModLoading { get; init; } = true;

	public IReadOnlyCollection<string>? SkippedModIds { get; init; }

	public Version? GameVersion { get; init; }

	public string? Language { get; init; }

	public Action<AssetReader, SchemaRegistry>? ConfigureAssets { get; init; }

	public Action<ModResourcePipeline, FileMountTable, AssetReader, LocalizationStore>? ConfigureResourcePipeline { get; init; }

	public Action<string>? Progress { get; init; }

	public bool SealContent { get; init; } = true;

	public bool SealAssets { get; init; } = true;

	public bool ComputeChecksum { get; init; } = true;
}

public sealed class EngineSession : IDisposable
{
	private readonly List<ModPackage> _packages;
	private readonly List<ModAssemblyLoadContext> _contexts;
	private readonly ModAssemblyRegistry _assemblyProviders;
	private readonly Dictionary<string, string> _extractedDirectories;
	private bool _disposed;

	internal EngineSession(
		FileMountTable files,
		ModFileSystem mountedAssets,
		AssetReader assets,
		GameContent content,
		ModRegistry registry,
		ModResourcePipeline resources,
		IReadOnlyList<Mod> loadedMods,
		List<ModPackage> packages,
		List<ModAssemblyLoadContext> contexts,
		ModAssemblyRegistry assemblyProviders,
		IReadOnlyList<ModLoadIssue> loadIssues,
		Dictionary<string, string> extractedDirectories)
	{
		Files = files;
		MountedAssets = mountedAssets;
		Assets = assets;
		Content = content;
		Registry = registry;
		Resources = resources;
		LoadedMods = loadedMods;
		_packages = packages;
		_contexts = contexts;
		_assemblyProviders = assemblyProviders;
		_extractedDirectories = extractedDirectories;
		LoadIssues = loadIssues;
	}

	public FileMountTable Files { get; }

	public ModFileSystem MountedAssets { get; }

	public AssetReader Assets { get; }

	public GameContent Content { get; }

	public ModRegistry Registry { get; }

	public ModResourcePipeline Resources { get; }

	public IReadOnlyList<Mod> LoadedMods { get; }

	public IReadOnlyList<ModPackage> Packages => _packages;

	public IReadOnlyList<ModLoadIssue> LoadIssues { get; }

	public IReadOnlyDictionary<string, string> ExtractedModDirectories => _extractedDirectories;

	public string? ModChecksum => Content.ModChecksum;

	public Assembly? TryResolveModAssembly(string modId, AssemblyName assemblyName)
	{
		if (_disposed || string.IsNullOrWhiteSpace(assemblyName.Name)) return null;

		if (_assemblyProviders.TryGetContext(modId, out var ownCtx) &&
		    ownCtx.Resolve(assemblyName) is { } ownAssembly)
			return ownAssembly;

		var package = _packages.FirstOrDefault(p => string.Equals(p.ModId, modId, StringComparison.OrdinalIgnoreCase));
		if (package?.Info?.Dependence is { } dependencies)
		{
			foreach (var dep in dependencies)
			{
				if (string.IsNullOrWhiteSpace(dep.Id)) continue;
				if (_assemblyProviders.TryGetContext(dep.Id, out var depCtx) &&
				    depCtx.Ships(assemblyName.Name) &&
				    depCtx.TryLoadOwn(assemblyName) is { } depAssembly)
					return depAssembly;
			}
		}

		if (_assemblyProviders.TryGetOwner(assemblyName.Name, null, out var owner) &&
		    owner.TryLoadOwn(assemblyName) is { } ownerAssembly)
			return ownerAssembly;

		return null;
	}

	/// <summary>
	/// Releases session resources, mounted mod archives, and mod assembly load contexts.
	/// Note: collectible mod contexts are reclaimed by the GC when they do not register custom ECS component
	/// structs into Arch's process-global <c>ArrayRegistry</c>/<c>ComponentRegistry</c>. Once a mod registers
	/// custom ECS components with Arch, Arch retains those types for the process lifetime, so disposal
	/// guarantees logical session isolation and reference cleanup rather than memory reclamation of that ALC.
	/// </summary>
	public void Dispose()
	{
		if (_disposed) return;
		_disposed = true;

		for (var i = _contexts.Count - 1; i >= 0; i--)
		{
			var context = _contexts[i];
			_assemblyProviders.Remove(context);
			context.Unload();
		}
		_contexts.Clear();

		foreach (var package in _packages)
			package.Dispose();
		_packages.Clear();

		Files.Dispose();
	}
}

public static class EngineHost
{
	public static EngineSession Load(EngineHostOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		var files = !string.IsNullOrWhiteSpace(options.DataDirectory) &&
		            !string.IsNullOrWhiteSpace(options.ModDirectory)
			? new FileMountTable(options.DataDirectory, options.ModDirectory)
			: new FileMountTable();

		var mountedAssets = new ModFileSystem();
		var packages = new List<ModPackage>();
		var contexts = new List<ModAssemblyLoadContext>();
		var assemblyProviders = new ModAssemblyRegistry();
		var contextsById = new Dictionary<string, ModAssemblyLoadContext>(StringComparer.Ordinal);
		var discovered = new List<(Mod Mod, ModPackage Package)>();
		var loadIssues = new List<ModLoadIssue>();
		var extractedDirectories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		var sharedAssemblies = BuildSharedAssemblies(options);

		try
		{
			if (options.BaseAssets is not null)
				mountedAssets.RegisterNamespace(options.BaseNamespace, options.BaseAssets);
			if (options.AdditionalNamespaces is not null)
			{
				foreach (var (ns, fs) in options.AdditionalNamespaces)
					mountedAssets.RegisterNamespace(ns, fs);
			}
			files.Mount(FileMountTable.Assets, mountedAssets);

			var content = GameContent.CreateDefault();
			if (!string.IsNullOrWhiteSpace(options.Language))
				content.Localization.SetLanguage(options.Language);

			var assets = new AssetReader(files.Root).RegisterDefaultOperators();
			assets.TryRegister(MapOperatorBuilder.Create(content.Schema));
			options.ConfigureAssets?.Invoke(assets, content.Schema);

			var registry = new ModRegistry();
			var resources = new ModResourcePipeline(files, assets, content);

			foreach (var mod in options.BuiltInMods)
				registry.RegisterBuiltIn(mod, mod.ModInfo);

			if (options.LoadModPackages)
				DiscoverPackages(options, files, content.Schema, content.Localization, registry, packages, contexts,
					contextsById, assemblyProviders, discovered, loadIssues, extractedDirectories, sharedAssemblies);

			options.Progress?.Invoke($"Loading all {packages.Count} modpacks…");

			var rejected = ModAssetMounter.MountAll(mountedAssets, packages, content.Localization);
			if (rejected.Count > 0)
				throw new ModLoadException(rejected.Count == 1 ? rejected[0] : null, ModLoadPhase.Commit, null,
					content.Localization.GetMessage("error-mod-mount-assets-failed",
						("count", rejected.Count), ("mods", string.Join(", ", rejected))));

			registry.Freeze();
			var order = ModLoadOrder.Resolve(registry.RegisteredMods, content.Localization, options.PrimaryModId);
			var loadedMods = ModInitializer.Initialize(order, content, assets);
			content.Schema.Refresh();

			BundlersLoader.Register(resources, files, content.Localization);
			options.ConfigureResourcePipeline?.Invoke(resources, files, assets, content.Localization);
			resources.LoadAll(loadedMods, options.AdditionalNamespaces?.Keys, options.GameVersion,
				options.StrictModLoading, loadIssues);
			content.Localization.LoadAll();

			if (options.SealContent)
				content.Seal();

			if (options.SealAssets)
				ModAssetMounter.Seal(mountedAssets);

			if (options.ComputeChecksum)
			{
				var checksumMods = ChecksumMods(loadedMods, discovered);
				content.ModChecksum = ModChecksum.Compute(checksumMods, packages, content.Commands, options.GameVersion);
			}

			options.Progress?.Invoke($"Already loaded {loadedMods.Count} modpacks");
			LogUtils.Logger(typeof(EngineHost)).LogInformation(
				"All mods finished loading: {Loaded} mod(s) loaded; load order: {Order}.",
				loadedMods.Count, string.Join(" → ", order.Select(mod => mod.ModInfo.Id)));

			return new EngineSession(
				files, mountedAssets, assets, content, registry, resources,
				loadedMods, packages, contexts, assemblyProviders, loadIssues.AsReadOnly(), extractedDirectories);
		}
		catch
		{
			for (var i = contexts.Count - 1; i >= 0; i--)
			{
				assemblyProviders.Remove(contexts[i]);
				contexts[i].Unload();
			}
			foreach (var package in packages) package.Dispose();
			files.Dispose();
			throw;
		}
	}

	private static void DiscoverPackages(
		EngineHostOptions options,
		FileMountTable files,
		SchemaRegistry schema,
		LocalizationStore localization,
		ModRegistry registry,
		List<ModPackage> packages,
		List<ModAssemblyLoadContext> contexts,
		Dictionary<string, ModAssemblyLoadContext> contextsById,
		ModAssemblyRegistry assemblyProviders,
		List<(Mod Mod, ModPackage Package)> discovered,
		List<ModLoadIssue> loadIssues,
		Dictionary<string, string> extractedDirectories,
		IReadOnlySet<string> sharedAssemblies)
	{
		if (!files.TryGetMounted(FileMountTable.Mods, out _))
		{
			LogUtils.Logger(typeof(EngineHost)).LogWarning(
				"{Warning}", localization.GetMessage("warning-mod-directory-missing"));
			return;
		}

		var fileSystem = files.Root;
		if (!fileSystem.DirectoryExists(FileMountTable.Mods))
		{
			LogUtils.Logger(typeof(EngineHost)).LogWarning(
				"{Warning}", localization.GetMessage("warning-mod-directory-missing"));
			return;
		}

		var skipped = options.SkippedModIds is null
			? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
			: new HashSet<string>(options.SkippedModIds, StringComparer.OrdinalIgnoreCase);

		var archives = fileSystem.EnumerateFiles(FileMountTable.Mods, "*", SearchOption.TopDirectoryOnly)
			.Where(path => string.Equals(path.GetExtensionWithDot(), ".zip", StringComparison.OrdinalIgnoreCase))
			.OrderBy(path => path.FullName, StringComparer.Ordinal)
			.ToArray();

		var opened = new List<(ModPackage Package, ModInfo Info)>(archives.Length);
		var transferred = new HashSet<ModPackage>(ReferenceEqualityComparer.Instance);
		var cacheRoot = FileMountTable.Data / "Cache";

		try
		{
			foreach (var archive in archives)
			{
				(ModPackage Package, ModInfo Info) entry;
				try
				{
					entry = OpenPackage(fileSystem, archive, schema, localization);
				}
				catch (Exception e) when (e is not ModLoadException)
				{
					var message = localization.GetMessage("error-mod-open-package-failed",
						("path", archive.FullName), ("error", e.Message));
					LogUtils.Logger(typeof(EngineHost)).LogError("{Error}\n{Exception}", message, e.ToString());
					throw new ModLoadException(null, ModLoadPhase.Discovery, archive.FullName, message, e);
				}

				if (skipped.Contains(entry.Info.Id))
				{
					LogUtils.Logger(typeof(EngineHost)).LogInformation(
						"Mod package '{PackageModId}' is skipped by the command line.", entry.Info.Id);
					entry.Package.Dispose();
					continue;
				}

				opened.Add(entry);
			}

			foreach (var entry in ModLoadOrder.OrderInfos(opened, static item => item.Info, localization))
			{
				var contextCount = contexts.Count;
				try
				{
					var mods = CreateEntryPoints(
						fileSystem, cacheRoot, entry.Package, entry.Info, localization,
						contexts, contextsById, assemblyProviders, out var context,
						options.StrictModLoading, loadIssues, extractedDirectories, sharedAssemblies);
					RegisterMods(registry, discovered, entry.Package, mods, entry.Info);
					if (context is not null) contextsById[context.ModId] = context;
					packages.Add(entry.Package);
					transferred.Add(entry.Package);

					LogUtils.Logger(typeof(EngineHost)).LogInformation(
						"Mod package '{FileName}' loaded as '{ModId}'.",
						Path.GetFileName(entry.Package.ZipPath), entry.Info.Id);
				}
				catch (ModLoadException)
				{
					DiscardContexts(contexts, contextsById, assemblyProviders, contextCount);
					throw;
				}
				catch (Exception e)
				{
					DiscardContexts(contexts, contextsById, assemblyProviders, contextCount);
					var message = localization.GetMessage("error-mod-load-package-failed",
						("file", Path.GetFileName(entry.Package.ZipPath)), ("mod", entry.Info.Id),
						("error", e.Message));
					LogUtils.Logger(typeof(EngineHost)).LogError("{Error}\n{Exception}", message, e.ToString());
					throw new ModLoadException(entry.Info.Id, ModLoadPhase.Discovery, entry.Package.ZipPath, message, e);
				}
			}

			LogUtils.Logger(typeof(EngineHost)).LogInformation(
				"Discovered {Count} mod package(s).", packages.Count);
		}
		finally
		{
			foreach (var entry in opened)
			{
				if (!transferred.Contains(entry.Package))
					entry.Package.Dispose();
			}
		}
	}

	private static (ModPackage Package, ModInfo Info) OpenPackage(
		IFileSystem fileSystem,
		UPath sourcePath,
		SchemaRegistry schema,
		LocalizationStore localization)
	{
		if (!fileSystem.TryGetPhysicalPath(sourcePath, out var zipPath))
			throw new InvalidOperationException(
				localization.GetMessage("error-mod-path-not-physical", ("path", $"{sourcePath}")));

		ModPackage? package = null;
		try
		{
			package = ModPackage.Open(zipPath, null, schema, localization);
			var info = package.Info
			           ?? throw new InvalidDataException(localization.GetMessage(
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

	private static IReadOnlyList<Mod> CreateEntryPoints(
		IFileSystem fileSystem,
		UPath cacheRoot,
		ModPackage package,
		ModInfo info,
		LocalizationStore localization,
		List<ModAssemblyLoadContext> contexts,
		Dictionary<string, ModAssemblyLoadContext> contextsById,
		ModAssemblyRegistry assemblyProviders,
		out ModAssemblyLoadContext? context,
		bool strict,
		List<ModLoadIssue> loadIssues,
		Dictionary<string, string> extractedDirectories,
		IReadOnlySet<string> sharedAssemblies)
	{
		context = null;

		var directory = ModExtractor.Extract(package, fileSystem, cacheRoot, localization);
		if (directory is null) return [new Mod()];
		extractedDirectories[package.ModId] = directory;

		var providers = new List<ModAssemblyLoadContext>();
		if (info.Dependence is { } dependence)
		{
			foreach (var required in dependence)
			{
				if (string.IsNullOrEmpty(required.Id)) continue;
				if (contextsById.TryGetValue(required.Id, out var provider)) providers.Add(provider);
			}
		}

		var mods = ModEntryPoints.Create(
			package.ModId, directory, providers, assemblyProviders, contexts,
			out var hasManagedAssemblies, out context, localization, strict, loadIssues, sharedAssemblies);

		if (hasManagedAssemblies && mods.Count == 0)
			throw new InvalidDataException(
				localization.GetMessage("error-mod-managed-entry-missing",
					("file", Path.GetFileName(package.ZipPath)), ("entry", nameof(Mod))));

		return mods.Count == 0 ? [new Mod()] : mods;
	}

	private static void RegisterMods(
		ModRegistry registry,
		List<(Mod Mod, ModPackage Package)> discovered,
		ModPackage package,
		IReadOnlyList<Mod> mods,
		ModInfo info)
	{
		var registered = new List<Mod>(mods.Count);
		try
		{
			foreach (var mod in mods)
			{
				registry.Register(mod, info);
				registered.Add(mod);
			}
		}
		catch
		{
			foreach (var mod in registered) registry.Unregister(mod);
			throw;
		}

		foreach (var mod in registered) discovered.Add((mod, package));
	}

	private static IReadOnlyList<Mod> ChecksumMods(
		IReadOnlyList<Mod> loadedMods,
		List<(Mod Mod, ModPackage Package)> discovered)
	{
		if (discovered.Count == 0) return loadedMods;

		var assetOnly = discovered.Where(entry => !entry.Package.ContributesToChecksum)
			.Select(entry => entry.Mod)
			.ToHashSet();

		return [.. loadedMods.Where(mod => !assetOnly.Contains(mod))];
	}

	private static HashSet<string> BuildSharedAssemblies(EngineHostOptions options)
	{
		var shared = new HashSet<string>(ModAssemblyLoadContext.DefaultCoreSharedAssemblies, StringComparer.OrdinalIgnoreCase);
		if (options.SharedAssemblies is not null)
		{
			foreach (var name in options.SharedAssemblies)
			{
				if (!string.IsNullOrWhiteSpace(name)) shared.Add(name);
			}
		}

		foreach (var mod in options.BuiltInMods)
		{
			var name = mod.GetType().Assembly.GetName().Name;
			if (!string.IsNullOrWhiteSpace(name)) shared.Add(name);
		}

		return shared;
	}

	private static void DiscardContexts(
		List<ModAssemblyLoadContext> contexts,
		Dictionary<string, ModAssemblyLoadContext> contextsById,
		ModAssemblyRegistry assemblyProviders,
		int keepCount)
	{
		while (contexts.Count > keepCount)
		{
			var context = contexts[^1];
			contexts.RemoveAt(contexts.Count - 1);
			contextsById.Remove(context.ModId);
			assemblyProviders.Remove(context);
			context.Unload();
		}
	}
}
