using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using EdgeOfPlain.Core.Utils;
using Linguini.Bundle;
using Linguini.Bundle.Builder;
using Linguini.Shared.Types.Bundle;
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

	public static bool TryGetBundle(CultureInfo? culture, out IReadBundle bundle)
	{
		lock (_gate)
		{
			var found = _bundles.Count > 0 ? FindBundle(culture) : null;

			bundle = found!;
			return found is not null;
		}
	}

	private static IReadBundle? FindBundle(string language)
	{
		return _bundles.TryGetValue(language, out var candidate) ? candidate : FindBundle(TryResolveCulture(language));

	}

	private static IReadBundle? FindBundle(CultureInfo? culture)
	{
		if (TryMatchCulture(culture, out var language)) return _bundles[language];

		return _bundles.GetValueOrDefault(DefaultLanguage);
	}

	private static bool TryMatchCulture(CultureInfo? culture, out string language)
	{
		// Walks en-US -> en, zh-Hans-CN -> zh-Hans -> zh, then stops at the invariant culture.
		for (var current = culture; current is { Name.Length: > 0 }; current = current.Parent)
		{
			language = NormalizeLanguage(current.Name);
			if (_bundles.ContainsKey(language)) return true;
		}

		language = string.Empty;
		return false;
	}

	public static IReadBundle GetBundle(string lang)
		=> TryGetBundle(lang, out var bundle)
			? bundle
			: throw new KeyNotFoundException($"No localization bundle was loaded for '{lang}'.");

	public static IReadBundle GetBundle(CultureInfo? culture)
		=> TryGetBundle(culture, out var bundle)
			? bundle
			: throw new KeyNotFoundException($"No localization bundle was loaded for '{culture?.Name}'.");

	public static IReadBundle GetBundle() => GetBundle(Globals.Language);

	public static string ResolveLanguage(string culture)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(culture);

		return ResolveLanguage(TryResolveCulture(culture));
	}

	public static string ResolveLanguage(CultureInfo? culture)
	{
		lock (_gate)
		{
			return _bundles.Count > 0 && TryMatchCulture(culture, out var language)
				? language
				: DefaultLanguage;
		}
	}

	public static void SetLanguage(string culture)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(culture);

		Globals.Language = TryResolveCulture(culture) ?? CultureInfo.GetCultureInfo(DefaultLanguage);
	}

	public static void SetLanguage(CultureInfo? culture)
	{
		Globals.Language = culture is null or { Name.Length: 0 }
			? CultureInfo.GetCultureInfo(DefaultLanguage)
			: culture;
	}

	public static string GetMessage(string id) => FormatMessage(id, null);

	public static string GetMessage(string id, IDictionary<string, object?>? arguments)
	{
		var fluentArguments = arguments is null or { Count: 0 } ? null : ToArguments(arguments);

		return FormatMessage(id, fluentArguments);
	}

	public static string GetMessage(string id, params (string Name, object? Value)[] arguments)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentNullException.ThrowIfNull(arguments);

		return arguments.Length == 0
			? FormatMessage(id, null)
			: FormatMessage(id, ToArguments(arguments));
	}

	private static string FormatMessage(string id, IDictionary<string, IFluentType>? arguments)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		if (!TryGetBundle(Globals.Language, out var bundle))
		{
			LogUtils.Logger(typeof(BundlersManager)).LogWarning(
				"No localization is loaded; using the message id '{Id}' as text.", id);
			return id;
		}

		var message = bundle.TryGetMessage(id, arguments, out _, out var text) ? text : null;
		if (message is not null) return message;

		LogUtils.Logger(typeof(BundlersManager)).LogWarning(
			"Localization message '{Id}' is missing in language '{Language}'; using the id as text.",
			id, Globals.Language.Name);

		return id;
	}

	private static Dictionary<string, IFluentType> ToArguments((string Name, object? Value)[] arguments)
	{
		var result = new Dictionary<string, IFluentType>(arguments.Length, StringComparer.Ordinal);

		foreach (var (name, value) in arguments)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			ArgumentNullException.ThrowIfNull(value, name);

			result[name] = ToFluentType(value);
		}

		return result;
	}

	private static Dictionary<string, IFluentType> ToArguments(IDictionary<string, object?> arguments)
	{
		var result = new Dictionary<string, IFluentType>(arguments.Count, StringComparer.Ordinal);

		foreach (var (name, value) in arguments)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			ArgumentNullException.ThrowIfNull(value, name);

			result[name] = ToFluentType(value);
		}

		return result;
	}

	private static IFluentType ToFluentType(object? value)
	{
		ArgumentNullException.ThrowIfNull(value);

		return value switch
		{
			IFluentType fluent => fluent,
			string text => (FluentString)text,
			bool flag => (FluentString)(flag ? "true" : "false"),
			sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
				=> (FluentNumber)Convert.ToDouble(value, CultureInfo.InvariantCulture),
			_ => (FluentString)(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty)
		};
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
		=> TryResolveCulture(language) is { } culture
			? culture
			: LogUnknownCulture(language);

	private static CultureInfo LogUnknownCulture(string language)
	{
		LogUtils.Logger(typeof(BundlersManager)).LogWarning(
			"'{Language}' is not a known culture; plural rules fall back to the invariant culture.", language);

		return CultureInfo.InvariantCulture;
	}

	private static CultureInfo? TryResolveCulture(string language)
	{
		try
		{
			return CultureInfo.GetCultureInfo(NormalizeLanguage(language));
		}
		catch(CultureNotFoundException)
		{
			return null;
		}
	}
}
