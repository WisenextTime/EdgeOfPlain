using System;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Mods;
using Microsoft.Extensions.Logging;
using Tomlyn;
using Zio;

namespace EdgeOfPlain.Client.Resource;

public static class ThemeLoader
{
	public const string DirectoryName = "Themes";

	public static bool Register(
		ModResourcePipeline pipeline,
		UiThemeRegistry themes,
		AssetReader assets)
		=> pipeline.TryRegister(DirectoryName, directory => Load(directory, themes, assets));

	public static void Load(
		ModResourceDirectory directory,
		UiThemeRegistry themes,
		AssetReader assets)
	{
		ArgumentNullException.ThrowIfNull(directory);
		ArgumentNullException.ThrowIfNull(themes);
		ArgumentNullException.ThrowIfNull(assets);

		var rootPrefix = $"{FileMountTable.AssetsRoot}/{directory.SourceMod.Id}/{DirectoryName}/";

		foreach (var file in directory.Files)
		{
			if (!string.Equals(file.GetExtensionWithDot(), ".toml", StringComparison.OrdinalIgnoreCase))
				continue;

			try
			{
				var relativeName = ResolveRelativeName(file, rootPrefix);
				var qualifiedName = $"{directory.SourceMod.Id}:{relativeName}";
				var text = assets.Load<string>(file);
				var theme = TomlSerializer.Deserialize<UiTheme>(text, SchemaRegistry.DefaultOptions);
				if (theme is null)
				{
					LogUtils.Logger(typeof(ThemeLoader)).LogWarning(
						"Theme file '{File}' deserialized to null and was skipped.", file);
					continue;
				}

				themes.Add(qualifiedName, theme);

				if (string.Equals(directory.SourceMod.Id, ClientAssets.Namespace, StringComparison.OrdinalIgnoreCase) &&
				    string.Equals(relativeName, "default", StringComparison.OrdinalIgnoreCase))
				{
					themes.Add("default", theme);
				}
			}
			catch (Exception e)
			{
				LogUtils.Logger(typeof(ThemeLoader)).LogError(
					"Failed to load theme '{File}': {Error}", file, e.Message);
			}
		}
	}

	private static string ResolveRelativeName(UPath file, string rootPrefix)
	{
		var full = file.FullName;
		var relative = full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
			? full[rootPrefix.Length..]
			: file.GetName();

		if (relative.EndsWith(".toml", StringComparison.OrdinalIgnoreCase))
			relative = relative[..^5];

		return relative.Replace('\\', '/');
	}
}
