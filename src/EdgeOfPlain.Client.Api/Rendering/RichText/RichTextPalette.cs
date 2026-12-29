using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Api.Rendering.RichText;

public static class RichTextPalette
{
	public static IReadOnlyDictionary<string, ColorF> Colors { get; } = BuildColors<ColorF>();

	public static bool TryParse(ReadOnlySpan<char> token, out ColorF color)
	{
		if (token.IsEmpty)
		{
			color = default;
			return false;
		}

		if (token[0] == '#')
		{
			try
			{
				color = ColorF.FromHex(token.ToString());
				return true;
			}
			catch (FormatException)
			{
				color = default;
				return false;
			}
		}

		return Colors.TryGetValue(token.ToString(), out color);
	}

	private static Dictionary<string, ColorF> BuildColors<
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)]
		TColor>() where TColor : struct
	{
		var colors = new Dictionary<string, ColorF>(StringComparer.OrdinalIgnoreCase);
		var type = typeof(TColor);

		foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Static))
		{
			if (property.PropertyType != typeof(TColor) || property.GetIndexParameters().Length != 0) continue;

			if (property.GetValue(null) is ColorF color) colors[property.Name] = color;
		}

		foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
		{
			if (field.FieldType != typeof(TColor)) continue;

			if (field.GetValue(null) is ColorF color) colors[field.Name] = color;
		}

		return colors;
	}
}
