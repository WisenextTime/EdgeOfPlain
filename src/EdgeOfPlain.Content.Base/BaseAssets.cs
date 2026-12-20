using System;
using System.Globalization;
using System.IO;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Localization;
using Zio;

namespace EdgeOfPlain.Content.Base;

public static class BaseAssets
{
	private static readonly Lazy<LocalizationStore> _fallbackLocalization = new(BuildFallbackLocalization);

	public static AssemblyResourceFileSystem Content { get; } = new(typeof(BaseAssets).Assembly);

	public static void LoadLocalizationInto(LocalizationStore target)
	{
		ArgumentNullException.ThrowIfNull(target);

		var bundlers = new UPath("/Bundlers");
		if (!Content.DirectoryExists(bundlers)) return;

		foreach (var file in Content.EnumerateFiles(bundlers, "*.ftl", SearchOption.TopDirectoryOnly))
		{
			var language = Path.GetFileNameWithoutExtension(file.FullName);
			if (string.IsNullOrWhiteSpace(language)) continue;

			target.RegisterResource(language, Content.ReadAllText(file));
		}
	}

	internal static string GetFallbackMessage(
		CultureInfo language,
		string id,
		params (string Name, object? Value)[] arguments)
		=> _fallbackLocalization.Value.GetMessage(language, id, arguments);

	private static LocalizationStore BuildFallbackLocalization()
	{
		var store = new LocalizationStore(CultureInfo.GetCultureInfo(LocalizationStore.DefaultLanguage));
		LoadLocalizationInto(store);
		store.LoadAll();
		return store;
	}
}
