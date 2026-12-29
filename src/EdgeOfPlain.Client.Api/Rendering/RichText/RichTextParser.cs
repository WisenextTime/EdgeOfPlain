using System;
using System.Collections.Generic;
using System.Text;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Api.Rendering.RichText;

public static class RichTextParser
{
	public static IReadOnlyList<RichTextSpan> Parse(string text) => Parse(text, ColorF.White);

	public static IReadOnlyList<RichTextSpan> Parse(string text, ColorF defaultColor)
	{
		if (string.IsNullOrEmpty(text)) return [];

		var spans = new List<RichTextSpan>();
		var colors = new Stack<ColorF>();
		var buffer = new StringBuilder();
		var current = defaultColor;
		var index = 0;

		while (index < text.Length)
		{
			var character = text[index];

			if (character == '<')
			{
				if (index + 1 < text.Length && text[index + 1] == '<')
				{
					buffer.Append('<');
					index += 2;
					continue;
				}

				var imageEnd = text.IndexOf('>', index + 1);

				if (imageEnd < 0)
				{
					buffer.Append(text, index, text.Length - index);
					break;
				}

				var id = text.AsSpan(index + 1, imageEnd - index - 1).Trim();

				if (!IsValidImageId(id))
				{
					buffer.Append(text, index, imageEnd - index + 1);
					index = imageEnd + 1;
					continue;
				}

				Flush();
				spans.Add(RichTextSpan.Image(id.ToString()));
				index = imageEnd + 1;
				continue;
			}

			if (character != '[')
			{
				buffer.Append(character);
				index++;
				continue;
			}

			if (index + 1 < text.Length && text[index + 1] == '[')
			{
				buffer.Append('[');
				index += 2;
				continue;
			}

			var end = text.IndexOf(']', index + 1);

			if (end < 0)
			{
				buffer.Append(text, index, text.Length - index);
				break;
			}

			var tag = text.AsSpan(index + 1, end - index - 1).Trim();
			index = end + 1;

			if (tag.IsEmpty)
			{
				buffer.Append("[]");
				continue;
			}

			if (tag.Length == 1 && tag[0] == '/')
			{
				Flush();
				current = colors.Count > 0 ? colors.Pop() : defaultColor;
				continue;
			}

			if (RichTextPalette.TryParse(tag, out var color))
			{
				Flush();
				colors.Push(current);
				current = color;
				continue;
			}

			buffer.Append('[').Append(tag).Append(']');
		}

		Flush();

		return spans;

		void Flush()
		{
			if (buffer.Length == 0) return;

			spans.Add(RichTextSpan.Text(buffer.ToString(), current));
			buffer.Clear();
		}
	}

	private static bool IsValidImageId(ReadOnlySpan<char> id)
	{
		if (id.IsEmpty) return false;

		foreach (var character in id)
			if (character == '<' || char.IsWhiteSpace(character))
				return false;

		return true;
	}
	
	public static string ToRaw(string text, bool keepIcon = true)
	{
		var final = text.Replace("[", "[[");
		return keepIcon ? final : final.Replace("<", "<<");
	}
}
