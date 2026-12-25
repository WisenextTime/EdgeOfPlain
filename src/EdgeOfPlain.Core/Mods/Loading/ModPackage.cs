using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Serialization;
using Tomlyn;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Core.Mods.Loading;

public sealed class ModPackage : IDisposable
{
	public const string ManifestName = "mod.toml";
	public const string AssetDirectoryName = "Asset";
	public const string OverriderDirectoryName = "Overrider";
	public const string ClientDirectoryName = "Client";

	private static readonly UPath _manifestPath = new("/" + ManifestName);
	private static readonly UPath _assetPath = new("/" + AssetDirectoryName);
	private static readonly UPath _overriderPath = new("/" + OverriderDirectoryName);
	private static readonly UPath _clientPath = new("/" + ClientDirectoryName);
	private static readonly UPath _contentPath = new("/" + ModResourcePipeline.TomlContentDirectory);

	private static readonly string[] _checksumExemptDirectories =
		["Bundlers", "Textures", "Shaders", "Themes", "UI"];

	private readonly ZipFileSystem _zip;

	private ModPackage(string modId, string zipPath, ZipFileSystem zip, IFileSystem assets, bool hasAssets,
		IReadOnlyDictionary<string, IFileSystem> overriders, ModInfo? info)
	{
		ModId = modId;
		ZipPath = zipPath;
		_zip = zip;
		Assets = assets;
		HasAssets = hasAssets;
		HasAssemblies = ContainsAssemblies(zip);
		HasClientAssemblies = ContainsClientAssemblies(zip);
		HasContents = assets.DirectoryExists(_contentPath)
			|| overriders.Values.Any(overrider => overrider.DirectoryExists(_contentPath));
		HasChecksumRelevantDirectories = ContainsChecksumRelevantDirectories(assets);
		Overriders = overriders;
		Info = info;
	}

	public string ModId { get; }
	public string ZipPath { get; }
	public IFileSystem Root => _zip;

	public IFileSystem Assets { get; }
	public IReadOnlyDictionary<string, IFileSystem> Overriders { get; }

	public ModInfo? Info { get; }

	public bool HasAssets { get; }

	public bool HasAssemblies { get; }

	public bool HasClientAssemblies { get; }

	public bool HasContents { get; }

	public bool HasChecksumRelevantDirectories { get; }

	public bool ContributesToChecksum => HasAssemblies || HasContents || HasChecksumRelevantDirectories;

	public static ModPackage Open(
		string zipPath,
		string? modId = null,
		SchemaRegistry? schema = null,
		LocalizationStore? localization = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
		var loc = localization ?? LocalizationStore.DefaultFallback;
		var tomlOptions = schema?.Options ?? SchemaRegistry.DefaultOptions;

		var zip = new ZipFileSystem(zipPath, isCaseSensitive: false);
		try
		{
			ModInfo? info = null;
			if (zip.FileExists(_manifestPath))
			{
				var parsed = TomlSerializer.Deserialize<ModInfo>(zip.ReadAllText(_manifestPath), tomlOptions);
				if (string.IsNullOrEmpty(parsed.Id))
					throw new InvalidDataException(loc.GetMessage(
						"error-mod-manifest-invalid-id", ("file", zipPath), ("manifest", ManifestName)));
				info = Normalize(parsed);
			}

			var idSource = modId ?? info?.Id ?? throw new InvalidDataException(loc.GetMessage(
				"error-mod-manifest-missing", ("file", zipPath), ("manifest", ManifestName)));
			var id = ModFileSystem.NormalizeNamespace(
				idSource);

			if (ModFileSystem.ReservedNamespaces.Contains(id))
				throw new InvalidDataException(loc.GetMessage(
					"error-mod-namespace-invalid", ("id", id)));

			var overriders = new Dictionary<string, IFileSystem>(StringComparer.OrdinalIgnoreCase);
			if (zip.DirectoryExists(_overriderPath))
			{
				foreach (var directory in zip.EnumerateDirectories(_overriderPath, "*", SearchOption.TopDirectoryOnly))
				{
					var target = directory.GetName();
					overriders[ModFileSystem.NormalizeNamespace(target)] =
						new SubFileSystem(zip, directory, owned: false, isCaseSensitive: false);
				}
			}

			var hasAssets = zip.DirectoryExists(_assetPath);
			IFileSystem assets = hasAssets
				? new SubFileSystem(zip, _assetPath, owned: false, isCaseSensitive: false)
				: new MemoryFileSystem();

			return new ModPackage(id, Path.GetFullPath(zipPath), zip, assets, hasAssets, overriders, info);
		}
		catch
		{
			zip.Dispose();
			throw;
		}
	}

	private static bool ContainsChecksumRelevantDirectories(IFileSystem assets)
	{
		if (!assets.DirectoryExists(UPath.Root)) return false;

		foreach (var directory in assets.EnumerateDirectories(UPath.Root, "*", SearchOption.TopDirectoryOnly))
		{
			if (!_checksumExemptDirectories.Contains(directory.GetName(), StringComparer.OrdinalIgnoreCase))
				return true;
		}

		return false;
	}

	public static bool IsClientAssemblyPath(UPath path)
	{
		var fullName = path.FullName;
		return fullName.StartsWith("/" + ClientDirectoryName + "/", StringComparison.OrdinalIgnoreCase);
	}

	private static bool ContainsAssemblies(IFileSystem zip)
		=> zip.EnumerateFiles(UPath.Root, "*", SearchOption.AllDirectories)
			.Any(path => !IsClientAssemblyPath(path) &&
			             string.Equals(path.GetExtensionWithDot(), ".dll", StringComparison.OrdinalIgnoreCase));

	private static bool ContainsClientAssemblies(IFileSystem zip)
		=> zip.DirectoryExists(_clientPath) &&
		   zip.EnumerateFiles(_clientPath, "*", SearchOption.AllDirectories)
			   .Any(path => string.Equals(path.GetExtensionWithDot(), ".dll", StringComparison.OrdinalIgnoreCase));

	private static ModInfo Normalize(ModInfo info)
	{
		var dependence = info.Dependence?
			.Select(required => string.IsNullOrEmpty(required.Id)
				? required
				: required with { Id = ModFileSystem.NormalizeNamespace(required.Id) })
			.ToArray();

		return info with { Id = ModFileSystem.NormalizeNamespace(info.Id), Dependence = dependence };
	}

	public void Dispose() => _zip.Dispose();
}
