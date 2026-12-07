using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using EdgeOfPlain.Core.Utils;
using Linguini.Bundle;
using Linguini.Bundle.Builder;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Core.Localizations;

public static class BundlersManager
{
	public const string DefaultLanguage = "en";

	private static readonly Lock _gate = new();
	private static readonly Dictionary<string, List<string>> _resources = new(StringComparer.Ordinal);
	private static Dictionary<string, IReadBundle> _bundles = [];
	private static bool _loaded;

	public static void RegisterResource(string lang, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(lang);
		ArgumentNullException.ThrowIfNull(text);

		var language = NormalizeLanguage(lang);

		lock (_gate)
		{
			if (_loaded) throw new InvalidOperationException("Bundlers is already loaded.");

			if (!_resources.TryGetValue(language, out var resources))
			{
				resources = [];
				_resources.Add(language, resources);
			}

			resources.Add(text);
		}
	}

	public static void LoadAll()
	{
		lock (_gate)
		{
			if (_loaded) return;

			var bundles = new Dictionary<string, IReadBundle>(StringComparer.Ordinal);

			foreach (var (language, resources) in _resources.OrderBy(pair => pair.Key, StringComparer.Ordinal))
			{
				try
				{
					var (bundle, errors) = LinguiniBuilder.Builder()
						.CultureInfo(ResolveCulture(language))
						.AddResources(resources)
						.Build();

					if (errors is { Count: > 0 })
						LogUtils.Logger(typeof(BundlersManager)).LogWarning(
							"Localization '{Language}' built with {ErrorCount} error(s): {Errors}",
							language, errors.Count, string.Join("; ", errors));

					bundles[language] = bundle.ToFrozenBundle();
				}
				catch(Exception exception)
				{
					LogUtils.Logger(typeof(BundlersManager)).LogError(
						"Failed to build localization '{Language}': {EMessage}", language, exception.Message);
				}
			}

			_bundles = bundles;
			_resources.Clear();
			_loaded = true;

			LogUtils.Logger(typeof(BundlersManager)).LogInformation(
				"Localization bundles loaded: {Languages}.", string.Join(", ", bundles.Keys));
		}
	}

	public static bool TryGetBundle(string lang, out IReadBundle bundle)
	{
		lock (_gate)
		{
			var found = _bundles.Count > 0 && !string.IsNullOrWhiteSpace(lang)
				? FindBundle(NormalizeLanguage(lang))
				: null;

			bundle = found!;
			return found is not null;
		}
	}

	private static IReadBundle? FindBundle(string language)
	{

		if (_bundles.TryGetValue(language, out var candidate)) return candidate;

		var separator = language.IndexOf('-');
		if (separator > 0 && _bundles.TryGetValue(language[..separator], out candidate)) return candidate;

		return _bundles.TryGetValue(DefaultLanguage, out candidate) ? candidate : null;
	}

	public static IReadBundle GetBundle(string lang)
		=> TryGetBundle(lang, out var bundle)
			? bundle
			: throw new KeyNotFoundException($"No localization bundle was loaded for '{lang}'.");

	public static IReadBundle GetBundle() => GetBundle(Globals.Language);

	public static string GetMessage(string id)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		if (!TryGetBundle(Globals.Language, out var bundle))
		{
			LogUtils.Logger(typeof(BundlersManager)).LogWarning(
				"No localization is loaded; using the message id '{Id}' as text.", id);
			return id;
		}

		var message = bundle.TryGetMessage(id, null, out _, out var text) ? text : null;
		if (message is not null) return message;

		LogUtils.Logger(typeof(BundlersManager)).LogWarning(
			"Localization message '{Id}' is missing in language '{Language}'; using the id as text.",
			id, Globals.Language);

		return id;
	}

	public static string NormalizeLanguage(string language)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(language);

		return language.Trim().Replace('_', '-').ToLowerInvariant();
	}

	internal static void Reset()
	{
		lock (_gate)
		{
			_resources.Clear();
			_bundles = [];
			_loaded = false;
		}
	}

	private static CultureInfo ResolveCulture(string language)
	{
		try
		{
			return new CultureInfo(language);
		}
		catch(CultureNotFoundException)
		{
			LogUtils.Logger(typeof(BundlersManager)).LogWarning(
				"'{Language}' is not a known culture; plural rules fall back to the invariant culture.", language);

			return CultureInfo.InvariantCulture;
		}
	}
}
