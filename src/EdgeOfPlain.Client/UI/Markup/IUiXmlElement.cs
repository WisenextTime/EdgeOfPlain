using Zio;

namespace EdgeOfPlain.Client.UI.Markup;

public readonly struct UiXmlContext(UiTheme? theme, UiBindings? bindings)
{
	public UiTheme? Theme { get; } = theme;

	public UiBindings? Bindings { get; } = bindings;

	public UPath ResolveTexture(string value)
	{
		if (string.IsNullOrWhiteSpace(value)) return UPath.Empty;
		return Theme?.ResolvePath(value) ?? new UPath(value);
	}
}

public interface IUiXmlElement
{
	bool TrySetXmlAttribute(string name, string value, in UiXmlContext context);

	bool TrySetXmlInnerText(string text, in UiXmlContext context) => false;
}
