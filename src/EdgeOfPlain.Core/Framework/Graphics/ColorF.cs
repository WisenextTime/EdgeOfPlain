using System;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Framework.Serialization;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Framework.Graphics;

public readonly record struct ColorF(byte R, byte G, byte B, byte A)
{
	public static ColorF Transparent => new(0, 0, 0, 0);

	public static ColorF White => new(255, 255, 255, 255);

	public static ColorF Black => new(0, 0, 0, 255);

	public static ColorF Gray => new(128, 128, 128, 255);

	public static ColorF Grey => new(128, 128, 128, 255);

	public static ColorF Silver => new(192, 192, 192, 255);

	public static ColorF LightGray => new(211, 211, 211, 255);

	public static ColorF DarkGray => new(169, 169, 169, 255);

	public static ColorF Red => new(255, 0, 0, 255);

	public static ColorF Maroon => new(128, 0, 0, 255);

	public static ColorF Orange => new(255, 165, 0, 255);

	public static ColorF Gold => new(255, 215, 0, 255);

	public static ColorF Yellow => new(255, 255, 0, 255);

	public static ColorF Olive => new(128, 128, 0, 255);

	public static ColorF Lime => new(0, 255, 0, 255);

	public static ColorF Green => new(0, 128, 0, 255);

	public static ColorF LimeGreen => new(50, 205, 50, 255);

	public static ColorF ForestGreen => new(34, 139, 34, 255);

	public static ColorF Teal => new(0, 128, 128, 255);

	public static ColorF Turquoise => new(64, 224, 208, 255);

	public static ColorF Cyan => new(0, 255, 255, 255);

	public static ColorF SkyBlue => new(135, 206, 235, 255);

	public static ColorF SteelBlue => new(70, 130, 180, 255);

	public static ColorF Blue => new(0, 0, 255, 255);

	public static ColorF Navy => new(0, 0, 128, 255);

	public static ColorF Indigo => new(75, 0, 130, 255);

	public static ColorF Purple => new(128, 0, 128, 255);

	public static ColorF Violet => new(238, 130, 238, 255);

	public static ColorF Magenta => new(255, 0, 255, 255);

	public static ColorF Pink => new(255, 192, 203, 255);

	public static ColorF Plum => new(221, 160, 221, 255);

	public static ColorF Orchid => new(218, 112, 214, 255);

	public static ColorF Brown => new(165, 42, 42, 255);

	public static ColorF Chocolate => new(210, 105, 30, 255);

	public static ColorF Peru => new(205, 133, 63, 255);

	public static ColorF Tan => new(210, 180, 140, 255);

	public static ColorF Beige => new(245, 245, 220, 255);

	public static ColorF Ivory => new(255, 255, 240, 255);

	public static ColorF Khaki => new(240, 230, 140, 255);

	public static ColorF Coral => new(255, 127, 80, 255);

	public static ColorF Salmon => new(250, 128, 114, 255);

	public static ColorF Tomato => new(255, 99, 71, 255);

	public static ColorF Crimson => new(220, 20, 60, 255);

	public static ColorF Azure => new(240, 255, 255, 255);

	public static ColorF MintCream => new(245, 255, 250, 255);

	public static ColorF Lavender => new(230, 230, 250, 255);

	public static ColorF SlateGray => new(112, 128, 144, 255);

	public static ColorF TianyiBlue => new(102, 204, 255, 255);
	public static ColorF AlingRed => new(238, 0, 0, 255);

	public const int NeutralFactionColorId = -1;
	public const int PlayerFactionColorCount = 16;

	public static FrozenDictionary<int, ColorF> FactionColors { get; } = CreateFactionColors();

	public static ColorF GetFactionColor(int playerId)
	{
		if (FactionColors.TryGetValue(playerId, out var color))
			return color;

		return playerId < 0
			? FactionColors[NeutralFactionColorId]
			: FactionColors[playerId % PlayerFactionColorCount];
	}

	private static FrozenDictionary<int, ColorF> CreateFactionColors()
		=> new Dictionary<int, ColorF>
		{
			[NeutralFactionColorId] = new(140, 150, 162, 255), // #8C96A2 Neutral Slate Gray
			[0] = new(46, 139, 255, 255),                      // #2E8BFF Azure Blue
			[1] = new(240, 50, 60, 255),                       // #F0323C Crimson Red
			[2] = new(255, 208, 38, 255),                      // #FFD026 Amber Gold
			[3] = new(34, 212, 90, 255),                       // #22D45A Emerald Green
			[4] = new(255, 120, 31, 255),                      // #FF781F Tangerine Orange
			[5] = new(28, 232, 240, 255),                      // #1CE8F0 Electric Cyan
			[6] = new(156, 77, 255, 255),                      // #9C4DFF Royal Violet
			[7] = new(255, 79, 168, 255),                      // #FF4FA8 Hot Rose
			[8] = new(166, 240, 40, 255),                      // #A6F028 Chartreuse Lime
			[9] = new(15, 148, 156, 255),                      // #0F949C Deep Teal
			[10] = new(158, 20, 56, 255),                      // #9E1438 Burgundy Wine
			[11] = new(255, 148, 130, 255),                    // #FF9482 Coral Peach
			[12] = new(184, 115, 51, 255),                     // #B87333 Bronze Copper
			[13] = new(223, 60, 232, 255),                     // #DF3CE8 Vivid Orchid
			[14] = new(108, 245, 194, 255),                    // #6CF5C2 Mint Seafoam
			[15] = new(240, 244, 250, 255),                    // #F0F4FA Pearl White
		}.ToFrozenDictionary();

	public static ColorF FromRgb(uint rgb) => new(
		(byte)(rgb >> 16 & 0xFF),
		(byte)(rgb >> 8 & 0xFF),
		(byte)(rgb & 0xFF),
		255);

	public static ColorF FromArgb(uint argb) => new(
		(byte)(argb >> 16 & 0xFF),
		(byte)(argb >> 8 & 0xFF),
		(byte)(argb & 0xFF),
		(byte)(argb >> 24 & 0xFF));

	public static ColorF FromRgba(uint rgba) => new(
		(byte)(rgba >> 24 & 0xFF),
		(byte)(rgba >> 16 & 0xFF),
		(byte)(rgba >> 8 & 0xFF),
		(byte)(rgba & 0xFF));

	public static ColorF FromHex(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		var text = value.AsSpan().Trim();

		if (!text.IsEmpty && text[0] == '#')
			text = text[1..];

		return text.Length switch
		{
			3 => new ColorF(Pair(text[0], text[0]), Pair(text[1], text[1]), Pair(text[2], text[2]), 255),
			4 => new ColorF(Pair(text[0], text[0]), Pair(text[1], text[1]), Pair(text[2], text[2]), Pair(text[3], text[3])),
			6 => new ColorF(Pair(text[0], text[1]), Pair(text[2], text[3]), Pair(text[4], text[5]), 255),
			8 => new ColorF(Pair(text[0], text[1]), Pair(text[2], text[3]), Pair(text[4], text[5]), Pair(text[6], text[7])),
			_ => throw new FormatException($"'{value}' is not a valid hexadecimal color."),
		};
	}

	public static ColorF FromRgbString(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		var text = value.Trim();

		if (!text.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
			return FromHex(text);

		var open = text.IndexOf('(');
		var close = text.LastIndexOf(')');

		if (open < 0 || close <= open)
			throw new FormatException($"'{value}' is not a valid color string.");

		var parts = text[(open + 1)..close]
			.Replace('/', ' ')
			.Split([',', ' '], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

		if (parts.Length is not (3 or 4))
			throw new FormatException($"'{value}' is not a valid color string.");

		return new ColorF(
			Component(parts[0]),
			Component(parts[1]),
			Component(parts[2]),
			parts.Length == 4 ? Alpha(parts[3]) : (byte)255);
	}

	public static ColorF FromHsv(float hue, float saturation, float value, byte alpha = 255)
	{
		var h = hue % 360f;

		if (h < 0f) h += 360f;

		var s = Math.Clamp(saturation, 0f, 1f);
		var v = Math.Clamp(value, 0f, 1f);
		var c = v * s;
		var x = c * (1f - MathF.Abs(h / 60f % 2f - 1f));
		var m = v - c;

		var (r, g, b) = (int)(h / 60f) switch
		{
			0 => (c, x, 0f),
			1 => (x, c, 0f),
			2 => (0f, c, x),
			3 => (0f, x, c),
			4 => (x, 0f, c),
			_ => (c, 0f, x),
		};

		return new ColorF(ToByte(r + m), ToByte(g + m), ToByte(b + m), alpha);
	}

	public ColorF WithAlpha(byte alpha) => this with { A = alpha };

	public ColorF WithAlpha(float alpha) => this with { A = ToByte(alpha) };

	public ColorF Lerp(ColorF other, float t)
	{
		t = Math.Clamp(t, 0f, 1f);

		return new ColorF(
			(byte)MathF.Round(R + (other.R - R) * t),
			(byte)MathF.Round(G + (other.G - G) * t),
			(byte)MathF.Round(B + (other.B - B) * t),
			(byte)MathF.Round(A + (other.A - A) * t));
	}

	private static byte ToByte(float value) => (byte)Math.Clamp(MathF.Round(value * 255f), 0f, 255f);

	private static byte Hex(char value) => value switch
	{
		>= '0' and <= '9' => (byte)(value - '0'),
		>= 'a' and <= 'f' => (byte)(value - 'a' + 10),
		>= 'A' and <= 'F' => (byte)(value - 'A' + 10),
		_ => throw new FormatException($"'{value}' is not a hexadecimal digit."),
	};

	private static byte Pair(char high, char low) => (byte)(Hex(high) << 4 | Hex(low));

	private static byte Component(string value)
	{
		if (value.EndsWith('%'))
			return ToByte(float.Parse(value[..^1], CultureInfo.InvariantCulture) / 100f);

		return (byte)Math.Clamp(int.Parse(value, CultureInfo.InvariantCulture), 0, 255);
	}

	private static byte Alpha(string value)
	{
		if (value.EndsWith('%'))
			return ToByte(float.Parse(value[..^1], CultureInfo.InvariantCulture) / 100f);

		var alpha = float.Parse(value, CultureInfo.InvariantCulture);

		return alpha > 1f ? ToByte(alpha / 255f) : ToByte(alpha);
	}

	public override string ToString()
		=> A == 255
			? $"#{R:X2}{G:X2}{B:X2}"
			: $"#{R:X2}{G:X2}{B:X2}{A:X2}";
}

public class ColorFSerializer : TomlConverter<ColorF>
{

	public override ColorF Read(TomlReader reader)
	{
		var hex = reader.GetString();
		reader.Read();
		return ColorF.FromRgbString(hex);
	}

	public override void Write(TomlWriter writer, ColorF value)
	{
		writer.WriteStringValue(value.ToString());
	}
}

public sealed class ColorFJsonConverter : JsonConverter<ColorF>, IJsonSchemaProvider
{
	public override ColorF Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.String)
			throw new JsonException($"Expected a color string, got {reader.TokenType}.");

		var text = reader.GetString() ?? throw new JsonException("Color string cannot be null.");
		return ColorF.FromRgbString(text);
	}

	public override void Write(Utf8JsonWriter writer, ColorF value, JsonSerializerOptions options)
		=> writer.WriteStringValue(value.ToString());

	public JsonObject CreateSchema(Type targetType) => new()
	{
		["type"] = "string",
	};
}