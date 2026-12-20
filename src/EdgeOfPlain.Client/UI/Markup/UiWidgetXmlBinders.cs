using System;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.UI.Layouts;
using EdgeOfPlain.Client.UI.Widgets;
using EdgeOfPlain.Client.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Logging;
using Microsoft.Extensions.Logging;
using EdgeOfPlain.Core.Framework.Localization;
using Zio;

namespace EdgeOfPlain.Client.UI.Markup;

public readonly struct UiXmlContext(
	UiTheme? theme,
	UiBindings? bindings,
	LocalizationStore? localization = null,
	IconCatalog? icons = null)
{
	public UiTheme? Theme { get; } = theme;

	public UiBindings? Bindings { get; } = bindings;

	public LocalizationStore Localization { get; } = localization ?? LocalizationStore.DefaultFallback;

	public IconCatalog? Icons { get; } = icons;

	public UPath ResolveTexture(string value)
	{
		if (string.IsNullOrWhiteSpace(value)) return UPath.Empty;
		return Theme?.ResolvePath(value) ?? new UPath(value);
	}

	public string ResolveText(string raw) => UiXmlParsers.ResolveText(raw, Localization);
}

public delegate bool UiXmlAttributeSetter(UiElement element, string name, string value, in UiXmlContext context);

public delegate bool UiXmlInnerTextSetter(UiElement element, string text, in UiXmlContext context);

public static class UiWidgetXmlBinders
{
	public static void RegisterDefaults(UiXmlLoader loader)
	{
		ArgumentNullException.ThrowIfNull(loader);

		loader.RegisterWidget("UiElement", static (_, _) => new UiElement());
		loader.RegisterWidget("Element", static (_, _) => new UiElement());
		loader.RegisterWidget("Panel", static (theme, _) => theme is null ? new Panel() : new Panel(theme));
		loader.RegisterWidget("ColorRect", static (_, _) => new ColorRect());
		loader.RegisterWidget("Label", static (_, _) => new Label());
		loader.RegisterWidget("RichTextLabel", static (_, ctx) => new RichTextLabel { Icons = ctx.Icons });
		loader.RegisterWidget("RichText", static (_, ctx) => new RichTextLabel { Icons = ctx.Icons });
		loader.RegisterWidget("LinearLayout", static (_, _) => new LinearLayout());
		loader.RegisterWidget("VStack", static (_, _) => new LinearLayout(LayoutDirection.Vertical));
		loader.RegisterWidget("HStack", static (_, _) => new LinearLayout(LayoutDirection.Horizontal));
		loader.RegisterWidget("TextureButton", static (theme, _) => theme is null ? new TextureButton() : new TextureButton(theme));
		loader.RegisterWidget("ColoredButton", static (theme, _) => theme is null ? new ColoredButton() : new ColoredButton(theme));

		loader.RegisterAttributeBinder<Label>(ApplyLabelAttribute, static (label, text, ctx) =>
		{
			label.Text = ctx.ResolveText(text);
			return true;
		});
		loader.RegisterAttributeBinder<RichTextLabel>(ApplyRichTextLabelAttribute, static (label, text, ctx) =>
		{
			label.Text = ctx.ResolveText(text);
			return true;
		});
		loader.RegisterAttributeBinder<UiButtonBase>(ApplyButtonAttribute, static (button, text, ctx) =>
		{
			button.Text.Text = ctx.ResolveText(text);
			return true;
		});
		loader.RegisterAttributeBinder<TextureButton>(ApplyTextureButtonAttribute);
		loader.RegisterAttributeBinder<LinearLayout>(ApplyLinearLayoutAttribute);

		loader.RegisterValueConverter<string>(static (raw, ctx) => ctx.ResolveText(raw));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseBool(raw, "bool"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseInt(raw, "int"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseUInt(raw, "uint"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseFloat(raw, "float"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseDouble(raw, "double"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseVector2(raw, "Vector2"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseColor(raw, "ColorF"));
		loader.RegisterValueConverter(static (raw, ctx) => ctx.ResolveTexture(raw));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseNineSlice(raw, "NineSlice"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseOutline(raw, "TextOutline"));
	}

	private static bool ApplyLabelAttribute(Label label, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "fontsize":
				label.TextSize = UiXmlParsers.ParseInt(value, name);
				return true;
			case "color":
				label.TextColor = UiXmlParsers.ParseColor(value, name);
				return true;
			case "textalign":
				label.TextAlignment = UiXmlParsers.ParseEnum<TextAlignment>(value, name);
				return true;
			case "linespacing":
				label.LineSpacing = UiXmlParsers.ParseFloat(value, name);
				return true;
			default:
				return false;
		}
	}

	private static bool ApplyRichTextLabelAttribute(RichTextLabel label, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "fontsize":
				label.TextSize = UiXmlParsers.ParseInt(value, name);
				return true;
			case "color":
				label.DefaultColor = UiXmlParsers.ParseColor(value, name);
				return true;
			case "textalign":
				label.TextAlignment = UiXmlParsers.ParseEnum<TextAlignment>(value, name);
				return true;
			case "linespacing":
				label.LineSpacing = UiXmlParsers.ParseFloat(value, name);
				return true;
			default:
				return false;
		}
	}

	private static bool ApplyButtonAttribute(UiButtonBase button, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "text":
				button.Text.Text = context.ResolveText(value);
				return true;
			case "fontsize":
			case "textsize":
				button.Text.TextSize = UiXmlParsers.ParseInt(value, name);
				return true;
			case "textcolor":
				button.Text.TextColor = UiXmlParsers.ParseColor(value, name);
				return true;
			case "textoutline":
				button.Text.Outline = UiXmlParsers.ParseOutline(value, name);
				return true;
			case "textalign":
			case "textalignment":
				button.Text.TextAlignment = UiXmlParsers.ParseEnum<TextAlignment>(value, name);
				return true;
			case "linespacing":
				button.Text.LineSpacing = UiXmlParsers.ParseFloat(value, name);
				return true;
			case "onclick":
				if (context.Bindings is not null && !context.Bindings.TryBindClick(value, button))
					LogUtils.Logger(typeof(UiWidgetXmlBinders)).LogWarning(
						"Unbound click handler '{Handler}' on button '{ButtonName}'.", value, button.Name);
				return true;
			default:
				return false;
		}
	}

	private static bool ApplyTextureButtonAttribute(TextureButton button, string name, string value, UiXmlContext context)
	{
		if (ApplyButtonAttribute(button, name, value, context)) return true;

		if (name.Equals("nineslice", StringComparison.OrdinalIgnoreCase))
		{
			button.Background = UiXmlParsers.ParseNineSlice(value, name);
			return true;
		}

		return false;
	}

	private static bool ApplyLinearLayoutAttribute(LinearLayout layout, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "padding":
				var (left, top, right, bottom) = UiXmlParsers.ParsePadding(value, name);
				layout.SetPadding(left, top, right, bottom);
				return true;
			case "mainalign":
				layout.MainAxisAlignment = UiXmlParsers.ParseEnum<MainAxisAlignment>(value, name);
				return true;
			case "crossalign":
				layout.CrossAxisAlignment = UiXmlParsers.ParseEnum<CrossAxisAlignment>(value, name);
				return true;
			default:
				return false;
		}
	}
}
