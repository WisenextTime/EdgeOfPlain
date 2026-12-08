using System;
using System.Collections.Generic;
using System.Text;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Rendering.RichText;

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

		void Flush()
		{
			if (buffer.Length == 0) return;

			spans.Add(RichTextSpan.Text(buffer.ToString(), current));
			buffer.Clear();
		}

		while (index < text.Length)
		{
			var character = text[index];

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

			if (tag[0] == '/')
			{
				if (colors.Count > 0 || tag.Length == 1)
				{
					Flush();

					if (tag.Length == 1)
					{
						colors.Clear();
						current = defaultColor;
					}
					else
					{
						current = colors.Pop();
					}
				}
				else
				{
					buffer.Append('[').Append(tag).Append(']');
				}

				continue;
			}

			if (TryParseImage(tag, out var id))
			{
				Flush();
				spans.Add(RichTextSpan.Image(id));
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
	}

	private static bool TryParseImage(ReadOnlySpan<char> tag, out string id)
	{
		id = string.Empty;

		if (tag.Length <= 4 || !tag[..4].Equals("img=", StringComparison.OrdinalIgnoreCase)) return false;

		var value = tag[4..].Trim();

		if (value.IsEmpty) return false;

		id = value.ToString();

		return true;
	}
}
