using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using EdgeOfPlain.Client.UI.Layouts;
using EdgeOfPlain.Client.UI.Widgets;
using EdgeOfPlain.Client.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Resources;

namespace EdgeOfPlain.Client.UI.Markup;

public static class UiXmlLoader
{
	private const string BaseAssetPrefix = "/assets/base/";

	private static readonly Dictionary<string, Func<UiTheme?, UiElement>> _factories =
		new(StringComparer.OrdinalIgnoreCase);

	private static readonly ConcurrentDictionary<Type, Func<string, UiXmlContext, object?>> _converters = new();

	private static readonly ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>> _propertyCache = new();

	static UiXmlLoader()
	{
		RegisterWidget("UiElement", _ => new UiElement());
		RegisterWidget("Element", _ => new UiElement());
		RegisterWidget("Panel", theme => theme is null ? new Panel() : new Panel(theme));
		RegisterWidget("ColorRect", _ => new ColorRect());
		RegisterWidget("Label", _ => new Label());
		RegisterWidget("RichTextLabel", _ => new RichTextLabel());
		RegisterWidget("RichText", _ => new RichTextLabel());
		RegisterWidget("LinearLayout", _ => new LinearLayout());
		RegisterWidget("VStack", _ => new LinearLayout(LayoutDirection.Vertical));
		RegisterWidget("HStack", _ => new LinearLayout(LayoutDirection.Horizontal));
		RegisterWidget("TextureButton", theme => theme is null ? new TextureButton() : new TextureButton(theme));
		RegisterWidget("ColoredButton", theme => theme is null ? new ColoredButton() : new ColoredButton(theme));

		RegisterValueConverter<string>(static (raw, _) => UiXmlParsers.ResolveText(raw));
		RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseBool(raw, "bool"));
		RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseInt(raw, "int"));
		RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseUInt(raw, "uint"));
		RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseFloat(raw, "float"));
		RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseDouble(raw, "double"));
		RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseVector2(raw, "Vector2"));
		RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseColor(raw, "ColorF"));
		RegisterValueConverter(static (raw, ctx) => ctx.ResolveTexture(raw));
		RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseNineSlice(raw, "NineSlice"));
		RegisterValueConverter(static (raw, _) => UiXmlParsers.ParseOutline(raw, "TextOutline"));
	}

	public static void RegisterWidget(string tag, Func<UiTheme?, UiElement> factory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(tag);
		ArgumentNullException.ThrowIfNull(factory);

		_factories[tag] = factory;
	}

	public static void RegisterValueConverter<T>(Func<string, UiXmlContext, T> converter)
	{
		ArgumentNullException.ThrowIfNull(converter);

		_converters[typeof(T)] = (raw, ctx) => converter(raw, ctx);
	}

	public static UiRoot LoadFromXml(
		string xml,
		UiBindings? bindings = null,
		UiTheme? defaultTheme = null,
		ISpriteBatch? measureBatch = null)
	{
		var root = new UiRoot();
		LoadInto(root, xml, bindings, defaultTheme, measureBatch);
		return root;
	}

	public static void LoadInto(
		UiRoot root,
		string xml,
		UiBindings? bindings = null,
		UiTheme? defaultTheme = null,
		ISpriteBatch? measureBatch = null)
	{
		ArgumentNullException.ThrowIfNull(root);
		ArgumentNullException.ThrowIfNull(xml);

		var document = XDocument.Parse(xml, LoadOptions.SetLineInfo);
		var docRoot = document.Root ?? throw new FormatException("UI XML document has no root element.");

		var theme = defaultTheme;
		if (theme is null && UiTheme.TryGetDefault(out var registeredDefault))
			theme = registeredDefault;

		root.Clear();

		if (docRoot.Name.LocalName.Equals("Ui", StringComparison.OrdinalIgnoreCase))
		{
			foreach (var attribute in docRoot.Attributes())
			{
				if (attribute.Name.LocalName.Equals("theme", StringComparison.OrdinalIgnoreCase))
					theme = ResolveTheme(attribute.Value, attribute);
				else
					throw Error(docRoot, $"Unknown attribute '{attribute.Name.LocalName}' on <{docRoot.Name.LocalName}>.");
			}

			if (theme is not null) root.TooltipOverlay.ApplyTheme(theme);

			foreach (var child in docRoot.Elements())
				root.Add(BuildElement(child, theme, bindings, measureBatch));
		}
		else
		{
			if (theme is not null) root.TooltipOverlay.ApplyTheme(theme);

			root.Add(BuildElement(docRoot, theme, bindings, measureBatch));
		}
	}

	public static void LoadAssetInto(
		UiRoot root,
		string assetPath,
		UiBindings? bindings = null,
		UiTheme? defaultTheme = null,
		ISpriteBatch? measureBatch = null)
	{
		ArgumentNullException.ThrowIfNull(root);
		ArgumentException.ThrowIfNullOrWhiteSpace(assetPath);

		var devPath = TryResolveDevFilePath(assetPath);
		var xml = devPath is not null
			? File.ReadAllText(devPath)
			: AssetsManager.LoadResource<string>(assetPath);

		LoadInto(root, xml, bindings, defaultTheme, measureBatch);
	}

	public static string? TryResolveDevFilePath(string assetPath)
	{
#if DEBUG
		if (!assetPath.StartsWith(BaseAssetPrefix, StringComparison.OrdinalIgnoreCase)) return null;

		var relative = assetPath[BaseAssetPrefix.Length..].Replace('/', Path.DirectorySeparatorChar);
		var directory = new DirectoryInfo(AppContext.BaseDirectory);

		while (directory is not null)
		{
			var candidate = Path.Combine(directory.FullName, "res", relative);
			if (File.Exists(candidate)) return candidate;

			directory = directory.Parent;
		}
#endif
		return null;
	}

	private static UiElement BuildElement(
		XElement node,
		UiTheme? inheritedTheme,
		UiBindings? bindings,
		ISpriteBatch? measureBatch)
	{
		var tag = node.Name.LocalName;
		if (!_factories.TryGetValue(tag, out var factory))
			throw Error(node, $"Unknown UI element '<{tag}>'.");

		var themeAttr = FindAttribute(node, "theme");
		var theme = themeAttr is not null ? ResolveTheme(themeAttr.Value, themeAttr) : inheritedTheme;

		var element = factory(theme);
		var context = new UiXmlContext(theme, bindings);

		ApplyAttributes(node, element, in context, measureBatch);

		foreach (var child in node.Elements())
			element.Add(BuildElement(child, theme, bindings, measureBatch));

		return element;
	}

	private static void ApplyAttributes(
		XElement node,
		UiElement element,
		in UiXmlContext context,
		ISpriteBatch? measureBatch)
	{
		var hasStretch = false;
		var stretchMargin = Vector2.Zero;
		HorizontalAlignment? hAlign = null;
		VerticalAlignment? vAlign = null;
		Vector2? margin = null;
		Vector2? size = null;
		Vector2? anchor = null;
		Vector2? position = null;
		Vector2? pivot = null;
		Vector2? anchorMin = null;
		Vector2? anchorMax = null;
		Vector2? offsetMin = null;
		Vector2? offsetMax = null;
		var hasTextAttr = false;

		foreach (var attr in node.Attributes())
		{
			var name = attr.Name.LocalName;
			var value = attr.Value;

			if (name.Equals("theme", StringComparison.OrdinalIgnoreCase)) continue;

			if (name.Equals("name", StringComparison.OrdinalIgnoreCase))
			{
				element.Name = value;
				continue;
			}

			try
			{
				if (TryApplyLayout(name, value,
					    ref hasStretch, ref stretchMargin,
					    ref hAlign, ref vAlign, ref margin, ref size,
					    ref anchor, ref position, ref pivot,
					    ref anchorMin, ref anchorMax, ref offsetMin, ref offsetMax))
					continue;

				if (element is IUiXmlElement custom && custom.TrySetXmlAttribute(name, value, in context))
				{
					if (name.Equals("text", StringComparison.OrdinalIgnoreCase)) hasTextAttr = true;
					continue;
				}

				if (TryApplyReflectedProperty(element, name, value, in context))
				{
					if (name.Equals("text", StringComparison.OrdinalIgnoreCase)) hasTextAttr = true;
					continue;
				}

				if (TryApplyBaseAlias(element, name, value, in context))
					continue;
			}
			catch (FormatException ex)
			{
				throw Error(attr, $"Invalid value '{value}' for attribute '{name}' on <{node.Name.LocalName}>: {ex.Message}", ex);
			}

			throw Error(attr, $"Unknown attribute '{name}' on <{node.Name.LocalName}>.");
		}

		if (!hasTextAttr && !node.HasElements && !string.IsNullOrWhiteSpace(node.Value) && element is IUiXmlElement textTarget)
		{
			textTarget.TrySetXmlInnerText(node.Value.Trim(), in context);
		}

		ApplyLayout(
			node,
			element,
			measureBatch,
			hasStretch,
			stretchMargin,
			hAlign,
			vAlign,
			margin,
			size,
			anchor,
			position,
			pivot,
			anchorMin,
			anchorMax,
			offsetMin,
			offsetMax);
	}

	private static void ApplyLayout(
		XElement node,
		UiElement element,
		ISpriteBatch? measureBatch,
		bool hasStretch,
		Vector2 stretchMargin,
		HorizontalAlignment? hAlign,
		VerticalAlignment? vAlign,
		Vector2? margin,
		Vector2? size,
		Vector2? anchor,
		Vector2? position,
		Vector2? pivot,
		Vector2? anchorMin,
		Vector2? anchorMax,
		Vector2? offsetMin,
		Vector2? offsetMax)
	{
		if (hasStretch)
		{
			element.SetStretch(stretchMargin);
		}
		else if (hAlign is { } h && vAlign is { } v)
		{
			var resolvedMargin = margin ?? Vector2.Zero;
			if (size is null && measureBatch is not null)
			{
				switch (element)
				{
					case Label label:
						label.SetAligned(measureBatch, h, v, resolvedMargin);
						break;
					case RichTextLabel richText:
						richText.SetAligned(measureBatch, h, v, resolvedMargin);
						break;
					default:
						element.SetAligned(h, v, size: null, margin: resolvedMargin);
						break;
				}
			}
			else
			{
				element.SetAligned(h, v, size, resolvedMargin);
			}
		}
		else if (hAlign is not null || vAlign is not null)
		{
			throw Error(node, $"<{node.Name.LocalName}> specifies only one of 'hAlign' or 'vAlign'; specify both or use 'align'.");
		}
		else if (anchor is { } a)
		{
			element.SetAnchored(a, position ?? Vector2.Zero, size ?? Vector2.Zero, pivot);
		}
		else if (anchorMin is not null || anchorMax is not null || offsetMin is not null || offsetMax is not null)
		{
			if (anchorMin is not null || anchorMax is not null)
				element.SetAnchors(anchorMin ?? element.AnchorMin, anchorMax ?? element.AnchorMax);
			if (offsetMin is not null || offsetMax is not null)
				element.SetOffsets(offsetMin ?? element.OffsetMin, offsetMax ?? element.OffsetMax);
			if (pivot is { } p)
				element.Pivot = p;
		}
		else if (size is { } s)
		{
			if (position is { } pos)
				element.SetAnchored(Vector2.Zero, pos, s, pivot);
			else
				element.SetSize(s);
		}
		else if (position is { } onlyPos)
		{
			element.SetAnchored(Vector2.Zero, onlyPos, Vector2.Zero, pivot);
		}
	}

	private static bool TryApplyLayout(
		string name,
		string value,
		ref bool hasStretch,
		ref Vector2 stretchMargin,
		ref HorizontalAlignment? hAlign,
		ref VerticalAlignment? vAlign,
		ref Vector2? margin,
		ref Vector2? size,
		ref Vector2? anchor,
		ref Vector2? position,
		ref Vector2? pivot,
		ref Vector2? anchorMin,
		ref Vector2? anchorMax,
		ref Vector2? offsetMin,
		ref Vector2? offsetMax)
	{
		switch (name.ToLowerInvariant())
		{
			case "stretch":
				hasStretch = true;
				stretchMargin = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "align":
				var (h, v) = UiXmlParsers.ParseAlignment(value, name);
				hAlign = h;
				vAlign = v;
				return true;
			case "halign":
				hAlign = UiXmlParsers.ParseEnum<HorizontalAlignment>(value, name);
				return true;
			case "valign":
				vAlign = UiXmlParsers.ParseEnum<VerticalAlignment>(value, name);
				return true;
			case "margin":
				margin = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "size":
				size = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "anchor":
				anchor = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "pos":
			case "position":
				position = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "pivot":
				pivot = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "anchormin":
				anchorMin = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "anchormax":
				anchorMax = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "offsetmin":
				offsetMin = UiXmlParsers.ParseVector2(value, name);
				return true;
			case "offsetmax":
				offsetMax = UiXmlParsers.ParseVector2(value, name);
				return true;
			default:
				return false;
		}
	}

	private static bool TryApplyReflectedProperty(
		UiElement element,
		string name,
		string value,
		in UiXmlContext context)
	{
		var properties = GetProperties(element.GetType());
		if (!properties.TryGetValue(name, out var property)) return false;

		var converted = ConvertValue(property.PropertyType, value, name, in context);
		property.SetValue(element, converted);
		return true;
	}

	private static bool TryApplyBaseAlias(
		UiElement element,
		string name,
		string value,
		in UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "texture":
				element.BackgroundTexture = context.ResolveTexture(value);
				return true;
			case "tint":
				element.BackgroundTint = UiXmlParsers.ParseColor(value, name);
				return true;
			case "nineslice":
				element.BackgroundNineSlice = UiXmlParsers.ParseNineSlice(value, name);
				return true;
			default:
				return false;
		}
	}

	private static object? ConvertValue(Type targetType, string value, string name, in UiXmlContext context)
	{
		var underlying = Nullable.GetUnderlyingType(targetType);
		if (underlying is not null)
		{
			var trimmed = value.Trim();
			if (trimmed.Length == 0 ||
			    trimmed.Equals("null", StringComparison.OrdinalIgnoreCase) ||
			    trimmed.Equals("none", StringComparison.OrdinalIgnoreCase))
				return null;

			targetType = underlying;
		}

		if (_converters.TryGetValue(targetType, out var converter))
			return converter(value, context);

		if (targetType.IsEnum)
			return UiXmlParsers.ParseEnum(targetType, value, name);

		throw new FormatException($"No XML value converter is registered for type '{targetType.Name}'.");
	}

	private static Dictionary<string, PropertyInfo> GetProperties(Type type)
		=> _propertyCache.GetOrAdd(type, static t =>
		{
			var map = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);
			foreach (var prop in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
			{
				if (!prop.CanWrite || prop.GetSetMethod(nonPublic: false) is null) continue;
				if (prop.GetIndexParameters().Length != 0) continue;

				if (!map.TryGetValue(prop.Name, out var existing) ||
				    prop.DeclaringType is { } declaring &&
				    existing.DeclaringType is { } existingDeclaring &&
				    declaring.IsSubclassOf(existingDeclaring))
				{
					map[prop.Name] = prop;
				}
			}

			return map;
		});

	private static UiTheme ResolveTheme(string name, IXmlLineInfo lineInfo)
	{
		if (UiTheme.TryGetTheme(name, out var theme)) return theme;
		throw Error(lineInfo, $"Unknown UI theme '{name}'.");
	}

	private static XAttribute? FindAttribute(XElement node, string localName)
	{
		foreach (var attr in node.Attributes())
		{
			if (attr.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase))
				return attr;
		}

		return null;
	}

	private static FormatException Error(IXmlLineInfo lineInfo, string message, Exception? inner = null)
	{
		var prefix = lineInfo.HasLineInfo()
			? $"Line {lineInfo.LineNumber}, Column {lineInfo.LinePosition}: "
			: string.Empty;
		return new FormatException(prefix + message, inner);
	}
}
