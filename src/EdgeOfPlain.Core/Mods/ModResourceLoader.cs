using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Game;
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
	public const string TomlContentDirectory = "Contents";

	private readonly FileMountTable _files;
	private readonly AssetReader _assets;
	private readonly GameContent _content;
	private readonly Dictionary<string, Action<ModResourceDirectory>> _loaders = new(StringComparer.Ordinal);

	public ModResourcePipeline(FileMountTable files, AssetReader assets, GameContent content)
	{
		_files = files ?? throw new ArgumentNullException(nameof(files));
		_assets = assets ?? throw new ArgumentNullException(nameof(assets));
		_content = content ?? throw new ArgumentNullException(nameof(content));
		_loaders[TomlContentDirectory] = LoadTomlContent;
	}

	public bool TryRegister(string directory, Action<ModResourceDirectory> loader)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		ArgumentNullException.ThrowIfNull(loader);

		return _loaders.TryAdd(directory, loader);
	}

	internal void LoadAll(IReadOnlyList<Mod> mods)
	{
		ArgumentNullException.ThrowIfNull(mods);

		foreach (var mod in mods) LoadMod(mod);

		LogUtils.Logger<ModResourcePipeline>().LogInformation(
			"Resource loading finished: {ModCount} mod(s) processed.", mods.Count);
	}

	private void LoadMod(Mod mod)
	{
		foreach (var (directory, loader) in _loaders)
		{
			var root = FileMountTable.Assets / mod.ModInfo.Id / directory;

			foreach (var resourceDirectory in EnumerateDirectories(mod, root))
			{
				try
				{
					loader(resourceDirectory);
				}
				catch (Exception e)
				{
					LogUtils.Logger<ModResourcePipeline>().LogError(
						"{Error}", _content.Localization.GetMessage("error-mod-load-resources-failed",
							("path", $"{resourceDirectory.Path}"), ("error", e.Message)));
				}
			}
		}
	}

	private IEnumerable<ModResourceDirectory> EnumerateDirectories(Mod mod, UPath root)
	{
		var fileSystem = _files.Root;
		if (!fileSystem.DirectoryExists(root)) return [];

		return fileSystem.EnumerateFiles(root, "*", SearchOption.AllDirectories)
			.GroupBy(path => path.GetDirectory().FullName, StringComparer.Ordinal)
			.OrderBy(group => group.Key, StringComparer.Ordinal)
			.Select(group => new ModResourceDirectory(
				new UPath(group.Key),
				mod.ModInfo,
				[.. group.OrderBy(file => file.FullName, StringComparer.Ordinal)]));
	}

	private void LoadTomlContent(ModResourceDirectory directory)
	{
		foreach (var file in directory.Files)
		{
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
				LogUtils.Logger<ModResourcePipeline>().LogError(
					"{Error}", _content.Localization.GetMessage("error-mod-load-content-failed",
						("file", $"{file}"), ("error", e.Message)));
			}
		}
	}
}
