using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using EdgeOfPlain.Core.Framework.Serialization;
using Tomlyn;
using Zio;

namespace EdgeOfPlain.Client.UI;

public sealed class UiThemeRegistry
{
	private readonly Dictionary<string, UiTheme> _themes = new(StringComparer.OrdinalIgnoreCase);

	public UiTheme Default => _themes["default"];

	public IReadOnlyDictionary<string, UiTheme> Themes => _themes;

	public void Add(string name, UiTheme theme)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(theme);
		_themes[name] = theme;
	}

	public bool TryGet(string name, [NotNullWhen(true)] out UiTheme? theme) => _themes.TryGetValue(name, out theme);

	public bool TryGetDefault([NotNullWhen(true)] out UiTheme? theme) => _themes.TryGetValue("default", out theme);

	public void Clear() => _themes.Clear();

	public void LoadFrom(IFileSystem assets, string name = "default", string basePath = "/Themes/")
	{
		ArgumentNullException.ThrowIfNull(assets);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		var text = assets.ReadAllText(new UPath(basePath + name + ".toml"));
		var theme = TomlSerializer.Deserialize<UiTheme>(text, SchemaRegistry.DefaultOptions);
		if (theme is not null) Add(name, theme);
	}
}
