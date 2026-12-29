using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using System.Text;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Api.Rendering.RichText;

public readonly record struct RichTextTextRun(string Content, float X, float Y, ColorF Color);

public readonly record struct RichTextImage(string Id, RectangleF Bounds);

public sealed class RichTextLayout
{
	private enum AtomKind
	{
		Text,
		Space,
		Newline,
		Image,
	}

	private readonly record struct Atom(string Content, AtomKind Kind, ColorF Color, float Width);

	private readonly record struct MeasuredRun(RichTextSpan Span, Vector2 Size, Vector2 Offset);

	private sealed class Line
	{
		public List<Atom> Atoms { get; } = [];

		public List<MeasuredRun> Runs { get; } = [];

		public float AtomsWidth { get; set; }

		public float Width { get; set; }
	}

	private RichTextLayout(IReadOnlyList<RichTextTextRun> texts, IReadOnlyList<RichTextImage> images, Vector2 size)
	{
		Texts = texts;
		Images = images;
		Size = size;
	}

	public const float DefaultLineSpacingRatio = 0.25f;

	public IReadOnlyList<RichTextTextRun> Texts { get; }

	public IReadOnlyList<RichTextImage> Images { get; }

	public Vector2 Size { get; }

	public static float DefaultLineSpacing(int textSize) => textSize * DefaultLineSpacingRatio;

	public static RichTextLayout Build(
		ISpriteBatch batch,
		IReadOnlyList<RichTextSpan> spans,
		int textSize,
		float? wrapWidth = null,
		TextAlignment alignment = TextAlignment.Left,
		float? containerWidth = null,
		float? lineSpacing = null)
	{
		ArgumentNullException.ThrowIfNull(batch);
		ArgumentNullException.ThrowIfNull(spans);

		if (spans.Count == 0) return new RichTextLayout([], [], Vector2.Zero);

		var lines = BuildLines(batch, spans, textSize, wrapWidth);
		var texts = new List<RichTextTextRun>();
		var images = new List<RichTextImage>();
		var contentWidth = 0f;
		var emptyLineHeight = 0f;
		var spacing = lineSpacing is { } value ? MathF.Max(0f, value) : DefaultLineSpacing(textSize);

		foreach (var line in lines) contentWidth = MathF.Max(contentWidth, line.Width);

		var alignmentWidth = containerWidth ?? contentWidth;
		var lineTop = 0f;

		for (var lineIndex = 0; lineIndex < lines.Count; lineIndex++)
		{
			var line = lines[lineIndex];
			var inkTop = 0f;
			var hasInk = false;

			foreach (var run in line.Runs.Where(run => run.Span.Kind == RichTextSpanKind.Text && !(run.Size.Y <= 0f)))
			{
				inkTop = hasInk ? MathF.Min(inkTop, run.Offset.Y) : run.Offset.Y;
				hasInk = true;
			}

			if (!hasInk) inkTop = 0f;

			var lineHeight = 0f;

			foreach (var run in line.Runs)
			{
				lineHeight = run.Span.Kind == RichTextSpanKind.Image
					? MathF.Max(lineHeight, run.Size.Y)
					: MathF.Max(lineHeight, run.Offset.Y + run.Size.Y - inkTop);
			}

			if (lineHeight <= 0f)
			{
				if (emptyLineHeight <= 0f) emptyLineHeight = batch.MeasureText("A", textSize).Y;
				lineHeight = emptyLineHeight;
				inkTop = 0f;
			}

			var offsetX = alignment switch
			{
				TextAlignment.Center => MathF.Max(0f, (alignmentWidth - line.Width) / 2f),
				TextAlignment.Right => MathF.Max(0f, alignmentWidth - line.Width),
				_ => 0f,
			};

			var cursor = offsetX;

			foreach (var run in line.Runs)
			{
				if (run.Span.Kind == RichTextSpanKind.Image)
				{
					images.Add(new RichTextImage(run.Span.Content, new RectangleF(
						cursor,
						lineTop,
						run.Size.X,
						run.Size.Y)));
				}
				else
				{
					texts.Add(new RichTextTextRun(run.Span.Content, cursor, lineTop - inkTop, run.Span.Color));
				}

				cursor += run.Size.X;
			}

			lineTop += lineHeight;

			if (lineIndex < lines.Count - 1) lineTop += spacing;
		}

		return new RichTextLayout(texts, images, new Vector2(contentWidth, lineTop));
	}

	private static List<Line> BuildLines(
		ISpriteBatch batch,
		IReadOnlyList<RichTextSpan> spans,
		int textSize,
		float? wrapWidth)
	{
		var maxWidth = wrapWidth is { } width and > 0f ? width : (float?)null;
		var lines = new List<Line>();
		var current = new Line();
		lines.Add(current);

		var skipSpaces = false;

		foreach (var atom in Tokenize(batch, spans, textSize))
		{
			if (atom.Kind == AtomKind.Newline)
			{
				TrimTrailingSpaces(current);

				if (skipSpaces)
				{
					lines.RemoveAt(lines.Count - 1);
					skipSpaces = false;
				}

				current = new Line();
				lines.Add(current);
				continue;
			}

			if (skipSpaces)
			{
				if (atom.Kind == AtomKind.Space) continue;

				skipSpaces = false;
			}

			if (atom.Kind == AtomKind.Space)
			{
				if (maxWidth is { } spaceLimit && current.AtomsWidth + atom.Width > spaceLimit)
				{
					if (current.Atoms.Count == 0) continue;

					WrapLine();
					skipSpaces = true;
					continue;
				}

				Append(atom);
				continue;
			}

			if (maxWidth is { } max && current.Atoms.Count > 0 && current.AtomsWidth + atom.Width > max) WrapLine();

			if (maxWidth is { } limit && atom.Width > limit)
			{
				foreach (var piece in SplitLongWord(batch, atom.Content, textSize, limit))
				{
					if (current.Atoms.Count > 0 && current.AtomsWidth + piece.Width > limit) WrapLine();

					Append(new Atom(piece.Content, atom.Kind, atom.Color, piece.Width));
				}

				continue;
			}

			Append(atom);
		}

		TrimTrailingSpaces(current);

		if (skipSpaces) lines.RemoveAt(lines.Count - 1);

		var measured = new List<Line>(lines.Count);

		foreach (var line in lines) measured.Add(MeasureLine(batch, line, textSize));

		return measured;

		void Append(Atom atom)
		{
			current.Atoms.Add(atom);
			current.AtomsWidth += atom.Width;
		}

		void WrapLine()
		{
			TrimTrailingSpaces(current);
			current = new Line();
			lines.Add(current);
		}
	}

	private static Line MeasureLine(ISpriteBatch batch, Line line, int textSize)
	{
		var runs = line.Runs;
		var buffer = new StringBuilder();
		var bufferColor = default(ColorF);
		var hasBuffer = false;

		runs.Clear();

		foreach (var atom in line.Atoms)
		{
			if (atom.Kind == AtomKind.Image)
			{
				Flush();
				runs.Add(new MeasuredRun(RichTextSpan.Image(atom.Content), new Vector2(textSize, textSize), Vector2.Zero));
				continue;
			}

			if (!hasBuffer || bufferColor != atom.Color)
			{
				Flush();
				hasBuffer = true;
				bufferColor = atom.Color;
			}

			buffer.Append(atom.Content);
		}

		Flush();

		line.Width = 0f;

		foreach (var run in runs) line.Width += run.Size.X;

		return line;

		void Flush()
		{
			if (!hasBuffer) return;

			var content = buffer.ToString();
			buffer.Clear();
			hasBuffer = false;

			runs.Add(new MeasuredRun(
				RichTextSpan.Text(content, bufferColor),
				batch.MeasureText(content, textSize),
				batch.MeasureTextOffset(content, textSize)));
		}
	}

	private static List<Atom> Tokenize(ISpriteBatch batch, IReadOnlyList<RichTextSpan> spans, int textSize)
	{
		var atoms = new List<Atom>();

		foreach (var span in spans)
		{
			if (span.Kind == RichTextSpanKind.Image)
			{
				atoms.Add(new Atom(span.Content, AtomKind.Image, span.Color, textSize));
				continue;
			}

			var content = span.Content;
			var index = 0;

			while (index < content.Length)
			{
				var character = content[index];

				if (character == '\r')
				{
					index++;
					continue;
				}

				if (character == '\n')
				{
					atoms.Add(new Atom("\n", AtomKind.Newline, span.Color, 0f));
					index++;
					continue;
				}

				if (TryReadEscape(content, index, out var escaped))
				{
					if (escaped == 'n')
						atoms.Add(new Atom("\n", AtomKind.Newline, span.Color, 0f));
					else if (escaped == '\\')
						atoms.Add(new Atom("\\", AtomKind.Text, span.Color, batch.MeasureText("\\", textSize).X));

					index += 2;
					continue;
				}

				if (character == ' ' || character == '\u3000')
				{
					var text = character.ToString();
					atoms.Add(new Atom(text, AtomKind.Space, span.Color, batch.MeasureText(text, textSize).X));
					index++;
					continue;
				}

				if (IsBreakable(character))
				{
					var length = GetLength(content, index);
					var text = content.Substring(index, length);
					atoms.Add(new Atom(text, AtomKind.Text, span.Color, batch.MeasureText(text, textSize).X));
					index += length;
					continue;
				}

				var start = index;

				while (index < content.Length)
				{
					var current = content[index];

					if (current == '\r'
						|| current == '\n'
						|| current == ' '
						|| current == '\u3000'
						|| IsBreakable(current)
						|| TryReadEscape(content, index, out _))
						break;

					index += GetLength(content, index);
				}

				var word = content.Substring(start, index - start);
				atoms.Add(new Atom(word, AtomKind.Text, span.Color, batch.MeasureText(word, textSize).X));
			}
		}

		return atoms;
	}

	private static bool TryReadEscape(string text, int index, out char escaped)
	{
		if (text[index] == '\\' && index + 1 < text.Length)
		{
			var next = text[index + 1];

			if (next is 'n' or 'r' or '\\')
			{
				escaped = next;
				return true;
			}
		}

		escaped = default;
		return false;
	}

	private static int GetLength(string text, int index)
		=> char.IsHighSurrogate(text[index])
		   && index + 1 < text.Length
		   && char.IsLowSurrogate(text[index + 1])
			? 2
			: 1;

	private static IEnumerable<(string Content, float Width)> SplitLongWord(
		ISpriteBatch batch,
		string text,
		int textSize,
		float limit)
	{
		var start = 0;

		while (start < text.Length)
		{
			var end = start + GetLength(text, start);

			while (end < text.Length)
			{
				var next = end + GetLength(text, end);
				var candidate = text.Substring(start, next - start);

				if (batch.MeasureText(candidate, textSize).X > limit) break;

				end = next;
			}

			var piece = text.Substring(start, end - start);

			yield return (piece, batch.MeasureText(piece, textSize).X);
			start = end;
		}
	}

	private static bool IsBreakable(char character) => character is >= '\u2e80' and <= '\ufaff';

	private static void TrimTrailingSpaces(Line line)
	{
		while (line.Atoms.Count > 0 && line.Atoms[^1].Kind == AtomKind.Space)
		{
			line.AtomsWidth -= line.Atoms[^1].Width;
			line.Atoms.RemoveAt(line.Atoms.Count - 1);
		}
	}
}
