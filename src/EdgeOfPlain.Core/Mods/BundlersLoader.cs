using System;
using System.IO;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Logging;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Core.Mods;

public static class BundlersLoader
{
	public const string DirectoryName = "Bundlers";
	public const string FileExtension = ".ftl";

	public static bool Register(ModResourcePipeline pipeline, FileMountTable files, LocalizationStore localization)
	{
		ArgumentNullException.ThrowIfNull(pipeline);
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(localization);
		return pipeline.TryRegister(DirectoryName, directory => Load(directory, files, localization));
	}

	private static void Load(ModResourceDirectory directory, FileMountTable files, LocalizationStore localization)
	{
		foreach (var file in directory.Files)
		{
			if (!string.Equals(file.GetExtensionWithDot(), FileExtension, StringComparison.OrdinalIgnoreCase)) continue;

			var language = Path.GetFileNameWithoutExtension(file.FullName);
			if (string.IsNullOrWhiteSpace(language))
			{
				LogUtils.Logger(typeof(BundlersLoader)).LogWarning(
					"Localization file '{File}' has no language in its name and was skipped.", file.FullName);
				continue;
			}

			localization.RegisterResource(language, files.Root.ReadAllText(file));

			LogUtils.Logger(typeof(BundlersLoader)).LogDebug(
				"Localization '{Language}' registered from '{File}'.", language, file.FullName);
		}
	}
}
