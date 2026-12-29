using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Resources;

namespace EdgeOfPlain.Client.Api.UI.Markup;

public sealed class UiXmlLoader
{
	private const string AssetsPrefix = "/assets/";

	private static readonly ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>> _propertyCache = new();

	private readonly Dictionary<string, Func<UiTheme?, UiXmlContext, UiElement>> _factories =
		new(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<Type, UiXmlAttributeSetter> _attributeBinders = [];
	private readonly Dictionary<Type, UiXmlInnerTextSetter> _innerTextBinders = [];
	private readonly Dictionary<Type, Func<string, UiXmlContext, object?>> _converters = [];

	private readonly UiThemeRegistry _themes;
	private readonly Func<AssetReader?> _assetReader;
	private readonly Func<LocalizationStore> _localization;
	private readonly Func<IconCatalog?> _icons;

	public UiXmlLoader(
		UiThemeRegistry? themes = null,
		Func<AssetReader?>? assetReader = null,
		Func<LocalizationStore>? localization = null,
		Func<IconCatalog?>? icons = null)
	{
		_themes = themes ?? new UiThemeRegistry();
		_assetReader = assetReader ?? (static () => null);
		_localization = localization ?? (static () => LocalizationStore.DefaultFallback);
		_icons = icons ?? (static () => null);

		UiWidgetXmlBinders.RegisterDefaults(this);
	}

	public UiThemeRegistry Themes => _themes;

	public void RegisterWidget(string tag, Func<UiTheme?, UiElement> factory)
	{
		ArgumentNullException.ThrowIfNull(factory);
		RegisterWidget(tag, (theme, _) => factory(theme));
	}

	public void RegisterWidget(string tag, Func<UiTheme?, UiXmlContext, UiElement> factory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(tag);
		ArgumentNullException.ThrowIfNull(factory);

		_factories[tag] = factory;
	}

	public void RegisterAttributeBinder<TElement>(
		Func<TElement, string, string, UiXmlContext, bool> attributeSetter,
		Func<TElement, string, UiXmlContext, bool>? innerTextSetter = null)
		where TElement : UiElement
	{
		ArgumentNullException.ThrowIfNull(attributeSetter);

		_attributeBinders[typeof(TElement)] = (element, name, value, in context)
			=> attributeSetter((TElement)element, name, value, context);

		if (innerTextSetter is not null)
			_innerTextBinders[typeof(TElement)] = (element, text, in context)
				=> innerTextSetter((TElement)element, text, context);
	}

	public void RegisterValueConverter<T>(Func<string, UiXmlContext, T> converter)
	{
		ArgumentNullException.ThrowIfNull(converter);

		_converters[typeof(T)] = (raw, ctx) => converter(raw, ctx);
	}

	internal Action RegisterWidgetWithRollback(string tag, Func<UiTheme?, UiXmlContext, UiElement> factory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(tag);
		ArgumentNullException.ThrowIfNull(factory);

		var hadPrevious = _factories.TryGetValue(tag, out var previous);
		_factories[tag] = factory;
		return () =>
		{
			if (!_factories.TryGetValue(tag, out var current) || !ReferenceEquals(current, factory)) return;
			if (hadPrevious && previous is not null) _factories[tag] = previous;
			else _factories.Remove(tag);
		};
	}

	internal Action RegisterAttributeBinderWithRollback<TElement>(
		Func<TElement, string, string, UiXmlContext, bool> attributeSetter,
		Func<TElement, string, UiXmlContext, bool>? innerTextSetter = null)
		where TElement : UiElement
	{
		ArgumentNullException.ThrowIfNull(attributeSetter);

		var type = typeof(TElement);
		var hadPreviousAttr = _attributeBinders.TryGetValue(type, out var previousAttr);
		var hadPreviousText = _innerTextBinders.TryGetValue(type, out var previousText);

		UiXmlAttributeSetter setter = (element, name, value, in context)
			=> attributeSetter((TElement)element, name, value, context);
		_attributeBinders[type] = setter;

		UiXmlInnerTextSetter? textSetter = null;
		if (innerTextSetter is not null)
		{
			textSetter = (element, text, in context)
				=> innerTextSetter((TElement)element, text, context);
			_innerTextBinders[type] = textSetter;
		}

		return () =>
		{
			if (_attributeBinders.TryGetValue(type, out var currentAttr) && ReferenceEquals(currentAttr, setter))
			{
				if (hadPreviousAttr && previousAttr is not null) _attributeBinders[type] = previousAttr;
				else _attributeBinders.Remove(type);
			}

			if (textSetter is not null &&
			    _innerTextBinders.TryGetValue(type, out var currentText) &&
			    ReferenceEquals(currentText, textSetter))
			{
				if (hadPreviousText && previousText is not null) _innerTextBinders[type] = previousText;
				else _innerTextBinders.Remove(type);
			}
		};
	}

	internal Action RegisterValueConverterWithRollback<T>(Func<string, UiXmlContext, T> converter)
	{
		ArgumentNullException.ThrowIfNull(converter);

		var type = typeof(T);
		var hadPrevious = _converters.TryGetValue(type, out var previous);
		Func<string, UiXmlContext, object?> wrapper = (raw, ctx) => converter(raw, ctx);
		_converters[type] = wrapper;

		return () =>
		{
			if (!_converters.TryGetValue(type, out var current) || !ReferenceEquals(current, wrapper)) return;
			if (hadPrevious && previous is not null) _converters[type] = previous;
			else _converters.Remove(type);
		};
	}

	public UiRoot LoadFromXml(
		string xml,
		UiBindings? bindings = null,
		UiTheme? defaultTheme = null,
		ISpriteBatch? measureBatch = null)
	{
		var root = new UiRoot();
		LoadInto(root, xml, bindings, defaultTheme, measureBatch);
		return root;
	}

	public void LoadInto(
		UiRoot root,
		string xml,
		UiBindings? bindings = null,
		UiTheme? defaultTheme = null,
		ISpriteBatch? measureBatch = null)
	{
		ArgumentNullException.ThrowIfNull(root);
		ArgumentNullException.ThrowIfNull(xml);

		var (built, theme, icons) = BuildDocument(xml, bindings, defaultTheme, measureBatch);

		// Commit atomically only after parsing, theme resolution, and bindings all succeed.
		root.Clear();
		root.Icons = icons;
		if (theme is not null) root.TooltipOverlay.ApplyTheme(theme);
		foreach (var element in built) root.Add(element);
	}

	public void LoadInto(
		UiElement container,
		string xml,
		UiBindings? bindings = null,
		UiTheme? defaultTheme = null,
		ISpriteBatch? measureBatch = null)
	{
		ArgumentNullException.ThrowIfNull(container);
		ArgumentNullException.ThrowIfNull(xml);

		if (container is UiRoot root)
		{
			LoadInto(root, xml, bindings, defaultTheme, measureBatch);
			return;
		}

		var (built, theme, icons) = BuildDocument(xml, bindings, defaultTheme, measureBatch);

		// Commit atomically only after parsing, theme resolution, and bindings all succeed.
		container.Clear();
		if (container.FindRoot() is { } owningRoot)
		{
			if (owningRoot.Icons is null) owningRoot.Icons = icons;
			if (theme is not null) owningRoot.TooltipOverlay.ApplyTheme(theme);
		}
		foreach (var element in built) container.Add(element);
	}

	public void LoadAssetInto(
		UiRoot root,
		string assetPath,
		UiBindings? bindings = null,
		UiTheme? defaultTheme = null,
		ISpriteBatch? measureBatch = null)
		=> LoadAssetInto((UiElement)root, assetPath, bindings, defaultTheme, measureBatch);

	public void LoadAssetInto(
		UiElement container,
		string assetPath,
		UiBindings? bindings = null,
		UiTheme? defaultTheme = null,
		ISpriteBatch? measureBatch = null)
	{
		ArgumentNullException.ThrowIfNull(container);
		ArgumentException.ThrowIfNullOrWhiteSpace(assetPath);

		var devPath = TryResolveDevFilePath(assetPath);
		string xml;
		if (devPath is not null)
		{
			xml = ReadAllTextWithRetry(devPath);
		}
		else
		{
			var reader = _assetReader()
			             ?? throw new InvalidOperationException($"Cannot load UI asset '{assetPath}' before an asset reader is attached.");
			xml = reader.Load<string>(assetPath);
		}

		LoadInto(container, xml, bindings, defaultTheme, measureBatch);
	}

	private (List<UiElement> Elements, UiTheme? Theme, IconCatalog? Icons) BuildDocument(
		string xml,
		UiBindings? bindings,
		UiTheme? defaultTheme,
		ISpriteBatch? measureBatch)
	{
		var document = XDocument.Parse(xml, LoadOptions.SetLineInfo);
		var docRoot = document.Root ?? throw new FormatException("UI XML document has no root element.");

		var theme = defaultTheme;
		if (theme is null && _themes.TryGetDefault(out var registeredDefault))
			theme = registeredDefault;

		var icons = _icons();
		var built = new List<UiElement>();

		if (docRoot.Name.LocalName.Equals("Ui", StringComparison.OrdinalIgnoreCase))
		{
			foreach (var attribute in docRoot.Attributes())
			{
				if (attribute.Name.LocalName.Equals("theme", StringComparison.OrdinalIgnoreCase))
					theme = ResolveTheme(attribute.Value, attribute);
				else
					throw Error(docRoot, $"Unknown attribute '{attribute.Name.LocalName}' on <{docRoot.Name.LocalName}>.");
			}

			foreach (var child in docRoot.Elements())
				built.Add(BuildElement(child, theme, bindings, icons, measureBatch));
		}
		else
		{
			built.Add(BuildElement(docRoot, theme, bindings, icons, measureBatch));
		}

		return (built, theme, icons);
	}

	public static string? TryResolveDevFilePath(string assetPath)
	{
#if DEBUG
		if (!assetPath.StartsWith(AssetsPrefix, StringComparison.OrdinalIgnoreCase)) return null;

		var relative = assetPath[AssetsPrefix.Length..].Replace('/', Path.DirectorySeparatorChar);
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

	private static string ReadAllTextWithRetry(string path)
	{
		for (var attempt = 0; ; attempt++)
		{
			try
			{
				return File.ReadAllText(path);
			}
			catch (IOException) when (attempt < 2)
			{
				System.Threading.Thread.Sleep(15);
			}
		}
	}

	private UiElement BuildElement(
		XElement node,
		UiTheme? inheritedTheme,
		UiBindings? bindings,
		IconCatalog? icons,
		ISpriteBatch? measureBatch)
	{
		var tag = node.Name.LocalName;
		if (!_factories.TryGetValue(tag, out var factory))
			throw Error(node, $"Unknown UI element '<{tag}>'.");

		var themeAttr = FindAttribute(node, "theme");
		var theme = themeAttr is not null ? ResolveTheme(themeAttr.Value, themeAttr) : inheritedTheme;

		var context = new UiXmlContext(theme, bindings, _localization(), icons);
		var element = factory(theme, context);

		ApplyAttributes(node, element, in context, measureBatch);

		foreach (var child in node.Elements())
			element.Add(BuildElement(child, theme, bindings, icons, measureBatch));

		return element;
	}

	private void ApplyAttributes(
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

				if (TryApplyBoundAttribute(element, name, value, in context))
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

		if (!hasTextAttr && !node.HasElements && !string.IsNullOrWhiteSpace(node.Value))
		{
			TryApplyBoundInnerText(element, node.Value.Trim(), in context);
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

	private bool TryApplyBoundAttribute(UiElement element, string name, string value, in UiXmlContext context)
	{
		for (var type = element.GetType(); type is not null && typeof(UiElement).IsAssignableFrom(type); type = type.BaseType)
		{
			if (_attributeBinders.TryGetValue(type, out var binder) && binder(element, name, value, in context))
				return true;
		}

		return false;
	}

	public bool TryApplyBoundInnerText(UiElement element, string text, in UiXmlContext context)
	{
		for (var type = element.GetType(); type is not null && typeof(UiElement).IsAssignableFrom(type); type = type.BaseType)
		{
			if (_innerTextBinders.TryGetValue(type, out var binder) && binder(element, text, in context))
				return true;
		}

		return false;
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

	private bool TryApplyReflectedProperty(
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
				element.BackgroundTint = context.ResolveColor(value, name);
				return true;
			case "nineslice":
				element.BackgroundNineSlice = context.ResolveNineSlice(value, name);
				return true;
			default:
				return false;
		}
	}

	private object? ConvertValue(Type targetType, string value, string name, in UiXmlContext context)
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

	private UiTheme ResolveTheme(string name, IXmlLineInfo lineInfo)
	{
		if (_themes.TryGet(name, out var theme)) return theme;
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
