using System;
using System.Collections.Generic;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.Models;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Pure tile rasterisation shared by the canvas (preview + commit) and the headless tool tests, so the
/// shapes the user drags out are the same code the self-test exercises.
/// </summary>
internal static class TileGeometry
{
	/// <summary>Tiles covered by a drag between two tiles for the given shape tool.</summary>
	public static IEnumerable<IntPoint> Shape(IntPoint start, IntPoint end, MapTool tool, bool filled)
	{
		if (tool != MapTool.Rectangle)
		{
			return Line(start, end);
		}

		return filled ? FilledRectangle(start, end) : RectangleOutline(start, end);
	}

	/// <summary>Bresenham line between two tiles, both ends included.</summary>
	public static IEnumerable<IntPoint> Line(IntPoint start, IntPoint end)
	{
		var x0 = start.X;
		var y0 = start.Y;
		var x1 = end.X;
		var y1 = end.Y;

		var dx = Math.Abs(x1 - x0);
		var dy = -Math.Abs(y1 - y0);
		var sx = x0 < x1 ? 1 : -1;
		var sy = y0 < y1 ? 1 : -1;
		var error = dx + dy;

		while (true)
		{
			yield return new IntPoint(x0, y0);

			if (x0 == x1 && y0 == y1)
			{
				yield break;
			}

			var doubled = 2 * error;
			if (doubled >= dy)
			{
				error += dy;
				x0 += sx;
			}

			if (doubled <= dx)
			{
				error += dx;
				y0 += sy;
			}
		}
	}

	public static IEnumerable<IntPoint> RectangleOutline(IntPoint start, IntPoint end)
	{
		var left = Math.Min(start.X, end.X);
		var right = Math.Max(start.X, end.X);
		var top = Math.Min(start.Y, end.Y);
		var bottom = Math.Max(start.Y, end.Y);

		if (left == right && top == bottom)
		{
			yield return start;
			yield break;
		}

		foreach (var tile in Line(new IntPoint(left, top), new IntPoint(right, top)))
		{
			yield return tile;
		}

		foreach (var tile in Line(new IntPoint(right, top), new IntPoint(right, bottom)))
		{
			yield return tile;
		}

		foreach (var tile in Line(new IntPoint(right, bottom), new IntPoint(left, bottom)))
		{
			yield return tile;
		}

		foreach (var tile in Line(new IntPoint(left, bottom), new IntPoint(left, top)))
		{
			yield return tile;
		}
	}

	public static IEnumerable<IntPoint> FilledRectangle(IntPoint start, IntPoint end)
	{
		var left = Math.Min(start.X, end.X);
		var right = Math.Max(start.X, end.X);
		var top = Math.Min(start.Y, end.Y);
		var bottom = Math.Max(start.Y, end.Y);

		for (var y = top; y <= bottom; y++)
		for (var x = left; x <= right; x++)
		{
			yield return new IntPoint(x, y);
		}
	}
}
