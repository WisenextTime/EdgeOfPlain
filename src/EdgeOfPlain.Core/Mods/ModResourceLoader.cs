using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Mods.Loading;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Core.Mods;

public sealed class ModResourceDirectory
{
	internal ModResourceDirectory(UPath path, ModInfo sourceMod, IReadOnlyList<UPath> files)
	{
		Path = path;
		SourceMod = sourceMod;
		Files = files;
	}

	public UPath Path { get; }

	public ModInfo SourceMod { get; }

	public IReadOnlyList<UPath> Files { get; }
}

public sealed class ModResourcePipeline
{
	public const string ContentDirectory = "Contents";

	private readonly FileMountTable _files;
	private readonly AssetReader _assets;
	private readonly GameContent _content;
	private readonly Dictionary<string, Action<ModResourceDirectory>> _loaders = new(StringComparer.Ordinal);

	private bool _strict = true;
	private List<ModLoadIssue>? _issues;

	public ModResourcePipeline(FileMountTable files, AssetReader assets, GameContent content)
	{
		_files = files ?? throw new ArgumentNullException(nameof(files));
		_assets = assets ?? throw new ArgumentNullException(nameof(assets));
		_content = content ?? throw new ArgumentNullException(nameof(content));
		_loaders[ContentDirectory] = LoadContent;
	}

	public bool TryRegister(string directory, Action<ModResourceDirectory> loader)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		ArgumentNullException.ThrowIfNull(loader);

		return _loaders.TryAdd(directory, loader);
	}

	internal void LoadAll(
		IReadOnlyList<Mod> mods,
		IEnumerable<string>? additionalNamespaces = null,
		Version? hostVersion = null,
		bool strict = true,
		List<ModLoadIssue>? issues = null)
	{
		ArgumentNullException.ThrowIfNull(mods);

		_strict = strict;
		_issues = issues;
		try
		{
			var modIds = new HashSet<string>(mods.Select(mod => mod.ModInfo.Id), StringComparer.Ordinal);
			if (additionalNamespaces is not null)
			{
				var version = hostVersion ?? Globals.GameVersion;
				foreach (var ns in additionalNamespaces
					         .Where(ns => !string.IsNullOrWhiteSpace(ns) && !modIds.Contains(ns))
					         .OrderBy(ns => ns, StringComparer.Ordinal))
				{
					LoadNamespace(new ModInfo(ns, version));
				}
			}

			foreach (var mod in mods) LoadNamespace(mod.ModInfo);

			LogUtils.Logger<ModResourcePipeline>().LogInformation(
				"Resource loading finished: {ModCount} mod(s) processed.", mods.Count);
		}
		finally
		{
			_strict = true;
			_issues = null;
		}
	}

	private void LoadNamespace(ModInfo modInfo)
	{
		foreach (var (directory, loader) in _loaders)
		{
			var root = FileMountTable.Assets / modInfo.Id / directory;

			foreach (var resourceDirectory in EnumerateDirectories(modInfo, root))
			{
				try
				{
					loader(resourceDirectory);
				}
				catch (ModLoadException)
				{
					throw;
				}
				catch (Exception e)
				{
					var message = _content.Localization.GetMessage("error-mod-load-resources-failed",
						("path", $"{resourceDirectory.Path}"), ("error", e.Message));
					LogUtils.Logger<ModResourcePipeline>().LogError("{Error}", message);
					if (_strict)
						throw new ModLoadException(modInfo.Id, ModLoadPhase.Commit, $"{resourceDirectory.Path}", message, e);
					_issues?.Add(new ModLoadIssue(modInfo.Id, ModLoadPhase.Commit, $"{resourceDirectory.Path}", message));
				}
			}
		}
	}

	private IEnumerable<ModResourceDirectory> EnumerateDirectories(ModInfo modInfo, UPath root)
	{
		var fileSystem = _files.Root;
		if (!fileSystem.DirectoryExists(root)) return [];

		return fileSystem.EnumerateFiles(root, "*", SearchOption.AllDirectories)
			.GroupBy(path => path.GetDirectory().FullName, StringComparer.Ordinal)
			.OrderBy(group => group.Key, StringComparer.Ordinal)
			.Select(group => new ModResourceDirectory(
				new UPath(group.Key),
				modInfo,
				[.. group.OrderBy(file => file.FullName, StringComparer.Ordinal)]));
	}

	private void LoadContent(ModResourceDirectory directory)
	{
		foreach (var file in directory.Files)
		{
			var ext = file.GetExtensionWithDot();
			if (!string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase) &&
			    !string.Equals(ext, ".jsonc", StringComparison.OrdinalIgnoreCase))
				continue;

			try
			{
				var content = ContentSerializer.Deserialize<ContentDef>(_assets.Load<string>(file), _content.Schema) ??
				              throw new InvalidDataException(
					              _content.Localization.GetMessage("error-mod-content-empty"));
				content.SourceMod = directory.SourceMod;
				_content.Store.Add(content);
			}
			catch (Exception e)
			{
				var message = _content.Localization.GetMessage("error-mod-load-content-failed",
					("file", $"{file}"), ("error", e.Message));
				LogUtils.Logger<ModResourcePipeline>().LogError("{Error}", message);
				if (_strict)
					throw new ModLoadException(directory.SourceMod.Id, ModLoadPhase.Commit, $"{file}", message, e);
				_issues?.Add(new ModLoadIssue(directory.SourceMod.Id, ModLoadPhase.Commit, $"{file}", message));
			}
		}
	}
}
