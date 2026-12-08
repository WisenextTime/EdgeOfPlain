using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Rendering.RichText;

public readonly record struct RichTextTextRun(string Content, float X, float Y, ColorF Color);

public readonly record struct RichTextImage(string Id, RectangleF Bounds);

public sealed class RichTextLayout
{
	private readonly record struct MeasuredRun(RichTextSpan Span, Vector2 Size, Vector2 Offset);

	private RichTextLayout(IReadOnlyList<RichTextTextRun> texts, IReadOnlyList<RichTextImage> images, Vector2 size)
	{
		Texts = texts;
		Images = images;
		Size = size;
	}

	public IReadOnlyList<RichTextTextRun> Texts { get; }

	public IReadOnlyList<RichTextImage> Images { get; }

	public Vector2 Size { get; }

	public static RichTextLayout Build(
		ISpriteBatch batch,
		IReadOnlyList<RichTextSpan> spans,
		int textSize)
	{
		ArgumentNullException.ThrowIfNull(batch);
		ArgumentNullException.ThrowIfNull(spans);

		if (spans.Count == 0) return new RichTextLayout([], [], Vector2.Zero);

		var texts = new List<RichTextTextRun>();
		var images = new List<RichTextImage>();
		var lines = SplitLines(spans);
		var lineTop = 0f;
		var width = 0f;
		var emptyLineHeight = 0f;

		foreach (var line in lines)
		{
			var runs = new List<MeasuredRun>(line.Count);
			var lineWidth = 0f;

			foreach (var span in line)
			{
				var isImage = span.Kind == RichTextSpanKind.Image;
				var size = isImage
					? new Vector2(textSize, textSize)
					: batch.MeasureText(span.Content, textSize);
				var offset = isImage ? Vector2.Zero : batch.MeasureTextOffset(span.Content, textSize);

				runs.Add(new MeasuredRun(span, size, offset));
				lineWidth += size.X;
			}

			var inkTop = 0f;
			var hasInk = false;

			foreach (var run in runs.Where(run => run.Span.Kind == RichTextSpanKind.Text && !(run.Size.Y <= 0f)))
			{
				inkTop = hasInk ? MathF.Min(inkTop, run.Offset.Y) : run.Offset.Y;
				hasInk = true;
			}

			if (!hasInk) inkTop = 0f;

			var lineHeight = 0f;

			foreach (var run in runs)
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

			var cursor = 0f;

			foreach (var run in runs)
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

			width = MathF.Max(width, lineWidth);
			lineTop += lineHeight;
		}

		return new RichTextLayout(texts, images, new Vector2(width, lineTop));
	}

	private static List<List<RichTextSpan>> SplitLines(IReadOnlyList<RichTextSpan> spans)
	{
		var lines = new List<List<RichTextSpan>> { new() };

		foreach (var span in spans)
		{
			if (span.Kind != RichTextSpanKind.Text)
			{
				lines[^1].Add(span);
				continue;
			}

			var segments = span.Content.Split('\n');

			for (var index = 0; index < segments.Length; index++)
			{
				if (index > 0) lines.Add(new List<RichTextSpan>());

				var segment = segments[index].EndsWith('\r') ? segments[index][..^1] : segments[index];

				if (segment.Length > 0) lines[^1].Add(RichTextSpan.Text(segment, span.Color));
			}
		}

		return lines;
	}
}
