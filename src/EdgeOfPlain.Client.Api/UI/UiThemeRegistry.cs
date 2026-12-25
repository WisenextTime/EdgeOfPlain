using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Serialization;
using Microsoft.Extensions.Logging;
using Tomlyn;
using Zio;

namespace EdgeOfPlain.Client.UI;

public sealed class UiThemeRegistry
{
	public const string ClientNamespace = "client";

	private readonly Dictionary<string, UiTheme> _themes = new(StringComparer.OrdinalIgnoreCase);

	public UiTheme Default
		=> TryGetDefault(out var theme)
			? theme
			: throw new KeyNotFoundException("Default UI theme 'default' is not registered.");

	public IReadOnlyDictionary<string, UiTheme> Themes => _themes;

	public void Add(string name, UiTheme theme)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(theme);
		_themes[name] = theme;
	}

	public bool Remove(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		return _themes.Remove(name);
	}

	public bool Remove(string name, UiTheme expectedTheme)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(expectedTheme);

		if (!_themes.TryGetValue(name, out var current) || !ReferenceEquals(current, expectedTheme))
			return false;

		return _themes.Remove(name);
	}

	public bool TryGet(string name, [NotNullWhen(true)] out UiTheme? theme)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			theme = null;
			return false;
		}

		if (_themes.TryGetValue(name, out theme))
			return true;

		if (!name.Contains(':'))
		{
			if (_themes.TryGetValue($"{ClientNamespace}:{name}", out theme))
				return true;

			var suffix = ":" + name;
			UiTheme? match = null;
			foreach (var (key, candidate) in _themes)
			{
				if (!key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
				if (match is not null)
				{
					theme = null;
					return false;
				}

				match = candidate;
			}

			if (match is not null)
			{
				theme = match;
				return true;
			}
		}

		theme = null;
		return false;
	}

	public bool TryGetDefault([NotNullWhen(true)] out UiTheme? theme) => TryGet("default", out theme);

	public void ResolveInheritance()
	{
		var logger = LogUtils.Logger<UiThemeRegistry>();

		foreach (var (key, theme) in _themes)
		{
			if (string.IsNullOrWhiteSpace(theme.Extends)) continue;

			if (!TryResolveParent(key, theme.Extends, out var parent))
			{
				logger.LogWarning(
					"UI theme '{ThemeKey}' extends unknown theme '{ParentKey}'.",
					key, theme.Extends);
				theme.Parent = null;
				continue;
			}

			if (CreatesCycle(key, theme, parent))
			{
				logger.LogError(
					"UI theme '{ThemeKey}' forms an inheritance cycle via '{ParentKey}'.",
					key, theme.Extends);
				theme.Parent = null;
				continue;
			}

			theme.Parent = parent;
		}
	}

	public void Clear() => _themes.Clear();

	public void LoadFrom(IFileSystem assets, string name = "default", string basePath = "/Themes/")
	{
		ArgumentNullException.ThrowIfNull(assets);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		var text = assets.ReadAllText(new UPath(basePath + name + ".toml"));
		var theme = TomlSerializer.Deserialize<UiTheme>(text, SchemaRegistry.DefaultOptions);
		if (theme is not null)
		{
			Add(name, theme);
			ResolveInheritance();
		}
	}

	private bool TryResolveParent(string childKey, string extendsName, [NotNullWhen(true)] out UiTheme? parent)
	{
		if (!extendsName.Contains(':'))
		{
			var colon = childKey.IndexOf(':');
			if (colon > 0)
			{
				var qualified = childKey[..(colon + 1)] + extendsName;
				if (_themes.TryGetValue(qualified, out parent))
					return true;
			}
		}

		return TryGet(extendsName, out parent);
	}

	private bool CreatesCycle(string childKey, UiTheme childTheme, UiTheme candidateParent)
	{
		var visited = new HashSet<UiTheme>(ReferenceEqualityComparer.Instance) { childTheme };
		UiTheme? current = candidateParent;

		while (current is not null)
		{
			if (!visited.Add(current)) return true;

			if (current.Parent is { } assignedParent)
			{
				current = assignedParent;
				continue;
			}

			if (string.IsNullOrWhiteSpace(current.Extends))
				break;

			var currentKey = FindKey(current) ?? childKey;
			if (!TryResolveParent(currentKey, current.Extends, out var next))
				break;

			current = next;
		}

		return false;
	}

	private string? FindKey(UiTheme theme)
	{
		foreach (var (key, value) in _themes)
		{
			if (ReferenceEquals(value, theme))
				return key;
		}

		return null;
	}
}
