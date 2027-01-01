using System;
using EdgeOfPlain.Client.Api.Rendering;
using EdgeOfPlain.Client.Api.UI.Layouts;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Logging;
using Microsoft.Extensions.Logging;
using EdgeOfPlain.Core.Framework.Localization;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Markup;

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
		if (value.StartsWith("$$", StringComparison.Ordinal))
			return Theme?.ResolvePath("$" + value[2..]) ?? new UPath("$" + value[2..]);
		if (value.StartsWith('$') && value.Length > 1)
		{
			var key = value[1..];
			if (Theme is not null && Theme.TryGetTexture(key, out var texture))
				return texture;
			throw new FormatException($"Unknown theme texture '{key}'.");
		}
		return Theme?.ResolvePath(value) ?? new UPath(value);
	}

	public ColorF ResolveColor(string value, string name)
	{
		var trimmed = value.Trim();
		if (trimmed.StartsWith('$') && trimmed.Length > 1)
		{
			var key = trimmed[1..];
			if (Theme is not null && Theme.TryGetColor(key, out var color))
				return color;
			throw new FormatException($"Unknown theme color '{key}' for '{name}'.");
		}
		return UiXmlParsers.ParseColor(value, name);
	}

	public NineSlice ResolveNineSlice(string value, string name)
	{
		var trimmed = value.Trim();
		if (trimmed.StartsWith('$') && trimmed.Length > 1)
		{
			var key = trimmed[1..];
			if (Theme is not null && Theme.TryGetNineSlice(key, out var slice))
				return slice;
			throw new FormatException($"Unknown theme nine-slice '{key}' for '{name}'.");
		}
		return UiXmlParsers.ParseNineSlice(value, name);
	}

	public float ResolveFloat(string value, string name)
	{
		var trimmed = value.Trim();
		if (trimmed.StartsWith('$') && trimmed.Length > 1)
		{
			var key = trimmed[1..];
			if (Theme is not null && Theme.TryGetNumber(key, out var number))
				return number;
			throw new FormatException($"Unknown theme number '{key}' for '{name}'.");
		}
		return UiXmlParsers.ParseFloat(value, name);
	}

	public string ResolveString(string key)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		if (Theme is not null && Theme.TryGetString(key, out var value))
			return value;
		throw new FormatException($"Unknown theme string '{key}'.");
	}

	public string ResolveText(string raw)
	{
		if (raw.StartsWith("$theme:", StringComparison.OrdinalIgnoreCase) && raw.Length > 7)
		{
			var resolved = ResolveString(raw[7..]);
			return UiXmlParsers.ResolveText(resolved, Localization);
		}
		return UiXmlParsers.ResolveText(raw, Localization);
	}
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
		loader.RegisterWidget("GridLayout", static (_, _) => new GridLayout());
		loader.RegisterWidget("Grid", static (_, _) => new GridLayout());
		loader.RegisterWidget("TextureButton", static (theme, _) => theme is null ? new TextureButton() : new TextureButton(theme));
		loader.RegisterWidget("ColoredButton", static (theme, _) => theme is null ? new ColoredButton() : new ColoredButton(theme));
		loader.RegisterWidget("Image", static (_, _) => new Image());
		loader.RegisterWidget("TextureRect", static (_, _) => new Image());
		loader.RegisterWidget("MapPreview", static (theme, _) => theme is null ? new MapPreview() : new MapPreview(theme));
		loader.RegisterWidget("Minimap", static (_, _) => new Minimap());
		loader.RegisterWidget("ProgressBar", static (theme, _) => theme is null ? new ProgressBar() : new ProgressBar(theme));
		loader.RegisterWidget("Switch", static (theme, _) => theme is null ? new Switch() : new Switch(theme));
		loader.RegisterWidget("Checkbox", static (theme, _) => theme is null ? new Checkbox() : new Checkbox(theme));
		loader.RegisterWidget("ScrollView", static (theme, _) => theme is null ? new ScrollView() : new ScrollView(theme));
		loader.RegisterWidget("Dropdown", static (theme, _) => theme is null ? new Dropdown() : new Dropdown(theme));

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
		loader.RegisterAttributeBinder<UiToggleBase>(ApplyToggleAttribute);
		loader.RegisterAttributeBinder<Dropdown>(ApplyDropdownAttribute);
		loader.RegisterAttributeBinder<ScrollView>(ApplyScrollViewAttribute);
		loader.RegisterAttributeBinder<Image>(ApplyImageAttribute);
		loader.RegisterAttributeBinder<Minimap>(ApplyMinimapAttribute);
		loader.RegisterAttributeBinder<ProgressBar>(ApplyProgressBarAttribute, static (bar, text, ctx) =>
		{
			bar.Text = ctx.ResolveText(text);
			return true;
		});
		loader.RegisterAttributeBinder<LinearLayout>(ApplyLinearLayoutAttribute);
		loader.RegisterAttributeBinder<GridLayout>(ApplyGridLayoutAttribute);

		loader.RegisterValueConverter<string>(static (raw, ctx) => ctx.ResolveText(raw));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseBool(raw, "bool"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseInt(raw, "int"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseUInt(raw, "uint"));
		loader.RegisterValueConverter(static (raw, ctx) => ctx.ResolveFloat(raw, "float"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseDouble(raw, "double"));
		loader.RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseVector2(raw, "Vector2"));
		loader.RegisterValueConverter(static (raw, ctx) => ctx.ResolveColor(raw, "ColorF"));
		loader.RegisterValueConverter(static (raw, ctx) => ctx.ResolveTexture(raw));
		loader.RegisterValueConverter(static (raw, ctx) => ctx.ResolveNineSlice(raw, "NineSlice"));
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
				label.TextColor = context.ResolveColor(value, name);
				return true;
			case "textalign":
				label.TextAlignment = UiXmlParsers.ParseEnum<TextAlignment>(value, name);
				return true;
			case "linespacing":
				label.LineSpacing = context.ResolveFloat(value, name);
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
				label.DefaultColor = context.ResolveColor(value, name);
				return true;
			case "textalign":
				label.TextAlignment = UiXmlParsers.ParseEnum<TextAlignment>(value, name);
				return true;
			case "linespacing":
				label.LineSpacing = context.ResolveFloat(value, name);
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
				button.Text.TextColor = context.ResolveColor(value, name);
				return true;
			case "textoutline":
				button.Text.Outline = UiXmlParsers.ParseOutline(value, name);
				return true;
			case "textalign":
			case "textalignment":
				button.Text.TextAlignment = UiXmlParsers.ParseEnum<TextAlignment>(value, name);
				return true;
			case "linespacing":
				button.Text.LineSpacing = context.ResolveFloat(value, name);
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
			button.Background = context.ResolveNineSlice(value, name);
			return true;
		}

		return false;
	}

	private static bool ApplyToggleAttribute(UiToggleBase toggle, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "checked":
				toggle.SetCheckedSilent(UiXmlParsers.ParseBool(value, name));
				return true;
			case "ontoggle":
				if (context.Bindings is not null && !context.Bindings.TryBindToggle(value, toggle))
					LogUtils.Logger(typeof(UiWidgetXmlBinders)).LogWarning(
						"Unbound toggle handler '{Handler}' on toggle '{ToggleName}'.", value, toggle.Name);
				return true;
			default:
				return false;
		}
	}

	private static bool ApplyDropdownAttribute(Dropdown dropdown, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "items":
			case "options":
				var parts = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
				var resolved = new string[parts.Length];
				for (var i = 0; i < parts.Length; i++)
					resolved[i] = context.ResolveText(parts[i]);
				dropdown.SetItems(resolved);
				return true;
			case "selectedindex":
				dropdown.SetInitialSelectedIndex(UiXmlParsers.ParseInt(value, name));
				return true;
			case "placeholder":
				dropdown.PlaceholderText = context.ResolveText(value);
				return true;
			case "fontsize":
			case "textsize":
				dropdown.TextSize = UiXmlParsers.ParseInt(value, name);
				return true;
			case "textcolor":
			case "color":
				dropdown.TextColor = context.ResolveColor(value, name);
				return true;
			case "textalign":
			case "textalignment":
				dropdown.TextAlignment = UiXmlParsers.ParseEnum<TextAlignment>(value, name);
				return true;
			case "onselect":
				if (context.Bindings is not null && !context.Bindings.TryBindSelect(value, dropdown))
					LogUtils.Logger(typeof(UiWidgetXmlBinders)).LogWarning(
						"Unbound select handler '{Handler}' on dropdown '{DropdownName}'.", value, dropdown.Name);
				return true;
			default:
				return false;
		}
	}

	private static bool ApplyScrollViewAttribute(ScrollView scrollView, string name, string value, UiXmlContext context)
	{
		if (!name.Equals("padding", StringComparison.OrdinalIgnoreCase)) return false;

		var (left, top, right, bottom) = UiXmlParsers.ParsePadding(value, name);
		scrollView.SetPadding(left, top, right, bottom);
		return true;
	}

	private static bool ApplyImageAttribute(Image image, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "texture":
				image.Texture = context.ResolveTexture(value);
				return true;
			case "tint":
				image.Tint = context.ResolveColor(value, name);
				return true;
			case "nineslice":
				image.NineSlice = context.ResolveNineSlice(value, name);
				return true;
			default:
				return false;
		}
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

	private static bool ApplyMinimapAttribute(Minimap minimap, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "padding":
				var (left, top, right, bottom) = UiXmlParsers.ParsePadding(value, name);
				minimap.SetPadding(left, top, right, bottom);
				return true;
			case "maptexture":
				minimap.MapTexture = context.ResolveTexture(value);
				return true;
			case "aspectratio":
			case "mapaspectratio":
				minimap.MapAspectRatio = context.ResolveFloat(value, name);
				return true;
			case "letterboxcolor":
				minimap.LetterboxColor = context.ResolveColor(value, name);
				return true;
			case "mapbackgroundcolor":
				minimap.MapBackgroundColor = context.ResolveColor(value, name);
				return true;
			case "maptint":
				minimap.MapTint = context.ResolveColor(value, name);
				return true;
			case "camerarectcolor":
				minimap.CameraRectColor = context.ResolveColor(value, name);
				return true;
			case "camerarectthickness":
				minimap.CameraRectThickness = context.ResolveFloat(value, name);
				return true;
			case "onnavigate":
				if (context.Bindings is not null && !context.Bindings.TryBindMinimapNavigate(value, minimap))
					LogUtils.Logger(typeof(UiWidgetXmlBinders)).LogWarning(
						"Unbound navigate handler '{Handler}' on minimap '{MinimapName}'.", value, minimap.Name);
				return true;
			default:
				return false;
		}
	}

	private static bool ApplyProgressBarAttribute(ProgressBar bar, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "fillpadding":
				var (left, top, right, bottom) = UiXmlParsers.ParsePadding(value, name);
				bar.SetFillPadding(left, top, right, bottom);
				return true;
			case "direction":
			case "filldirection":
				bar.FillDirection = UiXmlParsers.ParseEnum<ProgressFillDirection>(value, name);
				return true;
			case "fontsize":
			case "textsize":
				bar.TextSize = UiXmlParsers.ParseInt(value, name);
				return true;
			case "textcolor":
				bar.TextColor = context.ResolveColor(value, name);
				return true;
			case "textoutline":
				bar.TextOutline = UiXmlParsers.ParseOutline(value, name);
				return true;
			default:
				return false;
		}
	}

	private static bool ApplyGridLayoutAttribute(GridLayout layout, string name, string value, UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "padding":
				var (left, top, right, bottom) = UiXmlParsers.ParsePadding(value, name);
				layout.SetPadding(left, top, right, bottom);
				return true;
			case "spacing":
				layout.Spacing = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "cellsize":
				layout.CellSize = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "contentalign":
				var (ch, cv) = UiXmlParsers.ParseAlignment(value, name);
				layout.ContentHorizontalAlignment = ch;
				layout.ContentVerticalAlignment = cv;
				return true;
			case "cellalign":
				var (ih, iv) = UiXmlParsers.ParseAlignment(value, name);
				layout.CellHorizontalAlignment = ih;
				layout.CellVerticalAlignment = iv;
				return true;
			case "direction":
			case "flowdirection":
				layout.FlowDirection = UiXmlParsers.ParseEnum<LayoutDirection>(value, name);
				return true;
			default:
				return false;
		}
	}
}
