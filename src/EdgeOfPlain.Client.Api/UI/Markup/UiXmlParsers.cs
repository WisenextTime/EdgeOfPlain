using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Localization;

namespace EdgeOfPlain.Client.Api.UI.Markup;

public static class UiXmlParsers
{
	private static readonly Dictionary<string, ColorF> _namedColors = BuildNamedColors();

	private static Dictionary<string, ColorF> BuildNamedColors()
	{
		var map = new Dictionary<string, ColorF>(StringComparer.OrdinalIgnoreCase);
		foreach (var property in typeof(ColorF).GetProperties(BindingFlags.Public | BindingFlags.Static))
		{
			if (property.PropertyType == typeof(ColorF) && property.GetValue(null) is ColorF color)
				map[property.Name] = color;
		}

		return map;
	}

	public static float ParseFloat(string value, string name)
	{
		if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) &&
		    float.IsFinite(result))
			return result;

		throw new FormatException($"Invalid float value '{value}' for '{name}'.");
	}

	public static int ParseInt(string value, string name)
	{
		if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			return result;

		throw new FormatException($"Invalid integer value '{value}' for '{name}'.");
	}

	public static uint ParseUInt(string value, string name)
	{
		if (uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			return result;

		throw new FormatException($"Invalid unsigned integer value '{value}' for '{name}'.");
	}

	public static double ParseDouble(string value, string name)
	{
		if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) &&
		    double.IsFinite(result))
			return result;

		throw new FormatException($"Invalid double value '{value}' for '{name}'.");
	}

	public static bool ParseBool(string value, string name)
	{
		if (bool.TryParse(value, out var result))
			return result;

		throw new FormatException($"Invalid boolean value '{value}' for '{name}'.");
	}

	public static TEnum ParseEnum<TEnum>(string value, string name) where TEnum : struct, Enum
	{
		if (Enum.TryParse<TEnum>(value, ignoreCase: true, out var result) && Enum.IsDefined(result))
			return result;

		throw new FormatException($"Invalid {typeof(TEnum).Name} value '{value}' for '{name}'.");
	}

	public static object ParseEnum(Type enumType, string value, string name)
	{
		if (Enum.TryParse(enumType, value, ignoreCase: true, out var result) &&
		    Enum.IsDefined(enumType, result))
			return result;

		throw new FormatException($"Invalid {enumType.Name} value '{value}' for '{name}'.");
	}

	public static Vector2 ParseVector2(string value, string name)
	{
		var parts = SplitParts(value);
		return parts.Length switch
		{
			1 => new Vector2(ParseFloat(parts[0], name)),
			2 => new Vector2(ParseFloat(parts[0], name), ParseFloat(parts[1], name)),
			_ => throw new FormatException($"Expected 1 or 2 numbers for '{name}', got '{value}'."),
		};
	}

	public static (float Left, float Top, float Right, float Bottom) ParsePadding(string value, string name)
	{
		var parts = SplitParts(value);
		return parts.Length switch
		{
			1 => All(ParseFloat(parts[0], name)),
			2 => Pair(ParseFloat(parts[0], name), ParseFloat(parts[1], name)),
			4 => (ParseFloat(parts[0], name), ParseFloat(parts[1], name),
				ParseFloat(parts[2], name), ParseFloat(parts[3], name)),
			_ => throw new FormatException($"Expected 1, 2, or 4 numbers for '{name}', got '{value}'."),
		};

		static (float, float, float, float) All(float v) => (v, v, v, v);
		static (float, float, float, float) Pair(float h, float v) => (h, v, h, v);
	}

	public static ColorF ParseColor(string value, string name)
	{
		var trimmed = value.Trim();
		if (_namedColors.TryGetValue(trimmed, out var named)) return named;

		try
		{
			return ColorF.FromRgbString(trimmed);
		}
		catch (FormatException ex)
		{
			throw new FormatException($"Invalid color value '{value}' for '{name}'.", ex);
		}
	}

	public static TextOutline ParseOutline(string value, string name)
	{
		var trimmed = value.Trim();
		if (trimmed.Equals("none", StringComparison.OrdinalIgnoreCase)) return TextOutline.None;

		var comma = trimmed.IndexOf(',');
		if (comma < 0)
			throw new FormatException($"Expected 'thickness,color' for '{name}', got '{value}'.");

		var thickness = ParseFloat(trimmed[..comma].Trim(), name);
		var color = ParseColor(trimmed[(comma + 1)..].Trim(), name);
		return new TextOutline(thickness, color);
	}

	public static NineSlice ParseNineSlice(string value, string name)
	{
		var parts = SplitParts(value);
		if (parts.Length is not (8 or 9))
			throw new FormatException($"Expected 8 or 9 values for '{name}', got '{value}'.");

		var source = new Rectangle(
			ParseInt(parts[0], name),
			ParseInt(parts[1], name),
			ParseInt(parts[2], name),
			ParseInt(parts[3], name));
		var left = ParseFloat(parts[4], name);
		var top = ParseFloat(parts[5], name);
		var right = ParseFloat(parts[6], name);
		var bottom = ParseFloat(parts[7], name);
		var mode = NineSliceMode.Stretch;

		if (parts.Length == 9)
		{
			mode = int.TryParse(parts[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out var numericMode)
				? numericMode switch
				{
					0 => NineSliceMode.Stretch,
					1 => NineSliceMode.Tile,
					_ => throw new FormatException($"Invalid nine-slice mode '{parts[8]}' for '{name}'."),
				}
				: ParseEnum<NineSliceMode>(parts[8], name);
		}

		return new NineSlice(source, left, top, right, bottom, mode);
	}

	public static (HorizontalAlignment Horizontal, VerticalAlignment Vertical) ParseAlignment(string value, string name)
	{
		var parts = SplitParts(value);
		if (parts.Length != 2)
			throw new FormatException($"Expected 'Horizontal,Vertical' for '{name}', got '{value}'.");

		return (ParseEnum<HorizontalAlignment>(parts[0], name), ParseEnum<VerticalAlignment>(parts[1], name));
	}

	public static string ResolveText(string raw, LocalizationStore? localization = null)
	{
		if (raw.StartsWith("@@", StringComparison.Ordinal)) return raw[1..];
		if (raw.StartsWith('@') && raw.Length > 1)
			return (localization ?? LocalizationStore.DefaultFallback).GetMessage(raw[1..]);
		return raw;
	}

	private static string[] SplitParts(string value)
		=> value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
