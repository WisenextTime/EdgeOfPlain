using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>One selectable interface language.</summary>
public sealed record LanguageOption(string Code, string NativeName);

/// <summary>
/// Swaps the string <see cref="ResourceDictionary"/> merged into the application resources. Views bind
/// text with <c>{DynamicResource}</c>, so a swap retranslates the live window without rebuilding it.
/// </summary>
public static class LocalizationService
{
    private const string SentinelKey = "__localization";
    private const string ResourceUriFormat = "avares://EdgeOfPlain.MapEditor/Localization/Strings.{0}.axaml";

    private static readonly LanguageOption[] _options =
    [
        new("en", "English"),
        new("zh-Hans", "简体中文"),
    ];

    private static ResourceDictionary? _current;

    public static IReadOnlyList<LanguageOption> Languages => _options;

    public static string CurrentCode { get; private set; } = "en";

    public static event EventHandler? LanguageChanged;

    /// <summary>Language to start with when the user has no preference yet.</summary>
    public static string SystemLanguageCode() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
            ? "zh-Hans"
            : "en";

    public static string NativeName(string code) =>
        _options.FirstOrDefault(option => option.Code == code)?.NativeName ?? code;

    public static void Initialize(string? code) => Apply(Normalize(code) ?? SystemLanguageCode());

    public static void SetLanguage(string? code)
    {
        var normalized = Normalize(code);
        if (normalized is null || normalized == CurrentCode)
        {
            return;
        }

        Apply(normalized);
    }

    /// <summary>Looks up a string in the language that is currently applied.</summary>
    public static string Get(string key)
    {
        if (_current is not null && _current.TryGetResource(key, null, out var value) && value is string text)
        {
            return text;
        }

        return Application.Current?.TryGetResource(key, null, out var fallback) == true && fallback is string fallbackText
            ? fallbackText
            : key;
    }

    /// <summary>Formats a parameterised string; a broken template degrades to the raw template.</summary>
    public static string Format(string key, params object?[] args)
    {
        var template = Get(key);

        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    private static string? Normalize(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        "zh" or "zh-cn" or "zh-hans" or "zh-sg" or "zh-chs" => "zh-Hans",
        "en" or "en-us" or "en-gb" => "en",
        _ => null,
    };

    private static void Apply(string code)
    {
        var application = Application.Current;
        if (application is null)
        {
            CurrentCode = code;
            return;
        }

        var merged = application.Resources.MergedDictionaries;

        foreach (var dictionary in merged.Where(IsLocalizationDictionary).ToList())
        {
            merged.Remove(dictionary);
        }

        var loaded = Load(code) ?? Load("en");
        if (loaded is not null)
        {
            merged.Add(loaded);
        }

        _current = loaded;
        CurrentCode = loaded is null ? "en" : code;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    private static bool IsLocalizationDictionary(IResourceProvider provider)
    {
        try
        {
            return provider.TryGetResource(SentinelKey, null, out var value) && value is string;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static ResourceDictionary? Load(string code)
    {
        try
        {
            var uri = new Uri(string.Format(CultureInfo.InvariantCulture, ResourceUriFormat, code), UriKind.Absolute);
            return AvaloniaXamlLoader.Load(uri) as ResourceDictionary;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
