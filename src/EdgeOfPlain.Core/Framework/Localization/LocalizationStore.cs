using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using EdgeOfPlain.Core.Framework.Logging;
using Linguini.Bundle;
using Linguini.Bundle.Builder;
using Linguini.Shared.Types.Bundle;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Core.Framework.Localization;

public sealed class LocalizationStore
{
	public const string DefaultLanguage = "en";

	private static readonly Lazy<Dictionary<string, IReadBundle>> _sharedFallbackBundles = new(BuildFallbackBundles);

	private readonly Lock _gate = new();
	private readonly bool _isReadOnly;
	private readonly Dictionary<string, List<string>> _resources = new(StringComparer.Ordinal);
	private Dictionary<string, IReadBundle> _bundles = [];
	private bool _loaded;

	public LocalizationStore() : this(CultureInfo.CurrentCulture)
	{
	}

	public LocalizationStore(CultureInfo? language) : this(language, isReadOnly: false)
	{
	}

	internal LocalizationStore(CultureInfo? language, bool isReadOnly)
	{
		Language = language is null or { Name.Length: 0 }
			? CultureInfo.GetCultureInfo(DefaultLanguage)
			: language;
		_isReadOnly = isReadOnly;
	}

	public CultureInfo Language { get; private set; }

	public static LocalizationStore DefaultFallback { get; } = new(CultureInfo.GetCultureInfo(DefaultLanguage), isReadOnly: true);

	public void RegisterResource(string lang, string text)
	{
		ThrowIfReadOnly();
		ArgumentException.ThrowIfNullOrWhiteSpace(lang);
		ArgumentNullException.ThrowIfNull(text);

		var language = NormalizeLanguage(lang);

		lock (_gate)
		{
			if (_loaded) throw new InvalidOperationException("Localization store is already loaded.");

			if (!_resources.TryGetValue(language, out var resources))
			{
				resources = [];
				_resources.Add(language, resources);
			}

			resources.Add(text);
		}
	}

	public void LoadAll()
	{
		ThrowIfReadOnly();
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
						LogUtils.Logger<LocalizationStore>().LogWarning(
							"Localization '{Language}' built with {ErrorCount} error(s): {Errors}",
							language, errors.Count, string.Join("; ", errors));

					bundles[language] = bundle.ToFrozenBundle();
				}
				catch (Exception exception)
				{
					LogUtils.Logger<LocalizationStore>().LogError(
						"Failed to build localization '{Language}': {EMessage}", language, exception.Message);
				}
			}

			_bundles = bundles;
			_resources.Clear();
			_loaded = true;

			LogUtils.Logger<LocalizationStore>().LogInformation(
				"Localization bundles loaded: {Languages}.", string.Join(", ", bundles.Keys));
		}
	}

	public bool TryGetBundle(string lang, out IReadBundle bundle)
	{
		lock (_gate)
		{
			var found = _bundles.Count > 0 && !string.IsNullOrWhiteSpace(lang)
				? FindBundle(_bundles, NormalizeLanguage(lang))
				: null;

			bundle = found!;
			return found is not null;
		}
	}

	public bool TryGetBundle(CultureInfo? culture, out IReadBundle bundle)
	{
		lock (_gate)
		{
			var found = _bundles.Count > 0 ? FindBundle(_bundles, culture) : null;

			bundle = found!;
			return found is not null;
		}
	}

	public IReadBundle GetBundle(string lang)
		=> TryGetBundle(lang, out var bundle)
			? bundle
			: throw new KeyNotFoundException($"No localization bundle was loaded for '{lang}'.");

	public IReadBundle GetBundle(CultureInfo? culture)
		=> TryGetBundle(culture, out var bundle)
			? bundle
			: throw new KeyNotFoundException($"No localization bundle was loaded for '{culture?.Name}'.");

	public IReadBundle GetBundle() => GetBundle(Language);

	public string ResolveLanguage(string culture)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(culture);
		return ResolveLanguage(TryResolveCulture(culture));
	}

	public string ResolveLanguage(CultureInfo? culture)
	{
		lock (_gate)
		{
			return _bundles.Count > 0 && TryMatchCulture(_bundles, culture, out var language)
				? language
				: DefaultLanguage;
		}
	}

	public void SetLanguage(string culture)
	{
		ThrowIfReadOnly();
		ArgumentException.ThrowIfNullOrWhiteSpace(culture);
		Language = TryResolveCulture(culture) ?? CultureInfo.GetCultureInfo(DefaultLanguage);
	}

	public void SetLanguage(CultureInfo? culture)
	{
		ThrowIfReadOnly();
		Language = culture is null or { Name.Length: 0 }
			? CultureInfo.GetCultureInfo(DefaultLanguage)
			: culture;
	}

	private void ThrowIfReadOnly()
	{
		if (_isReadOnly)
			throw new InvalidOperationException("The default fallback localization store is read-only.");
	}

	public string GetMessage(string id) => FormatMessage(Language, id, null);

	public string GetMessage(string id, IDictionary<string, object?>? arguments)
	{
		var fluentArguments = arguments is null or { Count: 0 } ? null : ToArguments(arguments);
		return FormatMessage(Language, id, fluentArguments);
	}

	public string GetMessage(string id, params (string Name, object? Value)[] arguments)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentNullException.ThrowIfNull(arguments);

		return arguments.Length == 0
			? FormatMessage(Language, id, null)
			: FormatMessage(Language, id, ToArguments(arguments));
	}

	public string GetMessage(CultureInfo? language, string id, params (string Name, object? Value)[] arguments)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentNullException.ThrowIfNull(arguments);

		var targetLanguage = language is null or { Name.Length: 0 } ? Language : language;
		return arguments.Length == 0
			? FormatMessage(targetLanguage, id, null)
			: FormatMessage(targetLanguage, id, ToArguments(arguments));
	}

	private string FormatMessage(CultureInfo language, string id, IDictionary<string, IFluentType>? arguments)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		string? message = null;
		var hasLoadedBundle = false;
		lock (_gate)
		{
			if (_bundles.Count > 0)
			{
				hasLoadedBundle = true;
				var bundle = FindBundle(_bundles, language);
				if (bundle is not null && TryFormat(bundle, id, arguments, out var text)) message = text;
			}
		}

		if (message is null)
		{
			var fallback = _sharedFallbackBundles.Value;
			if (fallback.Count > 0)
			{
				var bundle = FindBundle(fallback, language);
				if (bundle is not null && TryFormat(bundle, id, arguments, out var fallbackText))
					message = fallbackText;
			}
		}

		if (message is not null) return message;

		if (!hasLoadedBundle)
		{
			LogUtils.Logger<LocalizationStore>().LogWarning(
				"No localization is loaded; using the message id '{Id}' as text.", id);
			return id;
		}

		LogUtils.Logger<LocalizationStore>().LogWarning(
			"Localization message '{Id}' is missing in language '{Language}'; using the id as text.",
			id, language.Name);

		return id;
	}

	private static IReadBundle? FindBundle(IReadOnlyDictionary<string, IReadBundle> bundles, string language)
		=> bundles.TryGetValue(language, out var candidate) ? candidate : FindBundle(bundles, TryResolveCulture(language));

	private static IReadBundle? FindBundle(IReadOnlyDictionary<string, IReadBundle> bundles, CultureInfo? culture)
	{
		if (TryMatchCulture(bundles, culture, out var language)) return bundles[language];
		return bundles.GetValueOrDefault(DefaultLanguage);
	}

	private static bool TryMatchCulture(
		IReadOnlyDictionary<string, IReadBundle> bundles,
		CultureInfo? culture,
		out string language)
	{
		for (var current = culture; current is { Name.Length: > 0 }; current = current.Parent)
		{
			language = NormalizeLanguage(current.Name);
			if (bundles.ContainsKey(language)) return true;
		}

		language = string.Empty;
		return false;
	}

	private static bool TryFormat(
		IReadBundle bundle,
		string id,
		IDictionary<string, IFluentType>? arguments,
		out string message)
	{
		if (bundle.TryGetMessage(id, arguments, out _, out var text))
		{
			message = text;
			return true;
		}

		message = string.Empty;
		return false;
	}

	private static Dictionary<string, IReadBundle> BuildFallbackBundles()
	{
		var bundles = new Dictionary<string, IReadBundle>(StringComparer.Ordinal);
		var resources = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		var assembly = typeof(LocalizationStore).Assembly;
		const string marker = ".Assets/Bundlers/";

		foreach (var resourceName in assembly.GetManifestResourceNames())
		{
			var markerIndex = resourceName.IndexOf(marker, StringComparison.Ordinal);
			if (markerIndex < 0) continue;

			var relative = resourceName[(markerIndex + marker.Length)..];
			if (relative.Contains('/') || !relative.EndsWith(".ftl", StringComparison.OrdinalIgnoreCase)) continue;

			using var stream = assembly.GetManifestResourceStream(resourceName);
			if (stream is null) continue;

			using var reader = new StreamReader(stream);
			var language = NormalizeLanguage(Path.GetFileNameWithoutExtension(relative));
			if (!resources.TryGetValue(language, out var texts))
			{
				texts = [];
				resources.Add(language, texts);
			}

			texts.Add(reader.ReadToEnd());
		}

		foreach (var (language, texts) in resources.OrderBy(pair => pair.Key, StringComparer.Ordinal))
		{
			try
			{
				var (bundle, errors) = LinguiniBuilder.Builder()
					.CultureInfo(ResolveCulture(language))
					.AddResources(texts)
					.Build();

				if (errors is { Count: > 0 })
					LogUtils.Logger<LocalizationStore>().LogWarning(
						"Embedded localization '{Language}' built with {ErrorCount} error(s): {Errors}",
						language, errors.Count, string.Join("; ", errors));

				bundles[language] = bundle.ToFrozenBundle();
			}
			catch (Exception exception)
			{
				LogUtils.Logger<LocalizationStore>().LogError(
					"Failed to build embedded localization '{Language}': {EMessage}", language, exception.Message);
			}
		}

		return bundles;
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
			_ => (FluentString)(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty),
		};
	}

	public static string NormalizeLanguage(string language)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(language);
		return language.Trim().Replace('_', '-').ToLowerInvariant();
	}

	private static CultureInfo ResolveCulture(string language)
		=> TryResolveCulture(language) is { } culture
			? culture
			: LogUnknownCulture(language);

	private static CultureInfo LogUnknownCulture(string language)
	{
		LogUtils.Logger<LocalizationStore>().LogWarning(
			"'{Language}' is not a known culture; plural rules fall back to the invariant culture.", language);
		return CultureInfo.InvariantCulture;
	}

	private static CultureInfo? TryResolveCulture(string language)
	{
		try
		{
			return CultureInfo.GetCultureInfo(NormalizeLanguage(language));
		}
		catch (CultureNotFoundException)
		{
			return null;
		}
	}
}
