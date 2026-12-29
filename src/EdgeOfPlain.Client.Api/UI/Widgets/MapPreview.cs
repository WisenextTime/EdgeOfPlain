using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Maps;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public sealed class MapPreview : UiElement
{
	private const int MaxGridDimension = 64;
	private const float SelectionInset = 6f;

	private static readonly ColorF _emptyColor = new(22, 30, 41, 255);
	private static readonly ColorF _waterColorA = new(35, 92, 155, 255);
	private static readonly ColorF _waterColorB = new(42, 105, 174, 255);
	private static readonly ColorF _rockColorA = new(102, 112, 122, 255);
	private static readonly ColorF _rockColorB = new(91, 101, 111, 255);
	private static readonly ColorF _groundColorA = new(75, 122, 67, 255);
	private static readonly ColorF _groundColorB = new(67, 111, 60, 255);

	private readonly List<Span> _spans = [];
	private int _gridWidth;
	private int _gridHeight;

	public MapPreview()
	{
	}

	public MapPreview(UiTheme theme)
	{
		if (theme.TryGetSprite(UiThemeKeys.Textures.Selection, UiThemeKeys.NineSlices.Selection, out var texture, out var slice))
		{
			SelectionTexture = texture;
			SelectionNineSlice = slice;
		}
	}

	public bool ShowSelectionFrame { get; set; } = true;

	public UPath SelectionTexture { get; set; }

	public NineSlice? SelectionNineSlice { get; set; }

	public ColorF FrameBackgroundColor { get; set; } = new(14, 20, 28, 255);

	public bool HasMap => _gridWidth > 0 && _gridHeight > 0;

	public int SpanCount => _spans.Count;

	public void ClearMap()
	{
		_spans.Clear();
		_gridWidth = 0;
		_gridHeight = 0;
	}

	public void SetMap(GameMap? gameMap)
	{
		if (gameMap is null || gameMap.Width <= 0 || gameMap.Height <= 0)
		{
			ClearMap();
			return;
		}

		BuildGrid(gameMap.Width, gameMap.Height, (x, y) => SampleGameMapColor(gameMap, x, y));
	}

	public void SetMap(Map map)
	{
		if (map.Tiles is null || map.Width <= 0 || map.Height <= 0)
		{
			ClearMap();
			return;
		}

		BuildGrid(map.Width, map.Height, (x, y) => SampleRawMapColor(map.Tiles[x, y], x, y));
	}

	protected override void OnDraw(ISpriteBatch batch)
	{
		if (Bounds.Width <= 0f || Bounds.Height <= 0f) return;

		var previewRect = ResolvePreviewRect();
		if (previewRect.Width <= 0f || previewRect.Height <= 0f) return;

		var baseLayer = (uint)Layer;

		batch.Draw(
			new RenderMetadata
			{
				Layer = baseLayer + 1,
				Color = FrameBackgroundColor,
				Size = new Vector2(previewRect.Width, previewRect.Height),
			},
			previewRect.X,
			previewRect.Y);

		if (HasMap && _spans.Count > 0)
		{
			var mapLayer = baseLayer + 2;
			var scaleX = previewRect.Width / _gridWidth;
			var scaleY = previewRect.Height / _gridHeight;

			foreach (var span in _spans)
			{
				var x0 = MathF.Floor(previewRect.X + span.X * scaleX);
				var x1 = MathF.Ceiling(previewRect.X + (span.X + span.Length) * scaleX);
				var y0 = MathF.Floor(previewRect.Y + span.Y * scaleY);
				var y1 = MathF.Ceiling(previewRect.Y + (span.Y + 1) * scaleY);

				batch.Draw(
					new RenderMetadata
					{
						Layer = mapLayer,
						Color = span.Color,
						Size = new Vector2(MathF.Max(1f, x1 - x0), MathF.Max(1f, y1 - y0)),
					},
					x0,
					y0);
			}
		}

		if (ShowSelectionFrame && SelectionTexture is { IsNull: false, IsEmpty: false })
		{
			var frameRect = new RectangleF(
				previewRect.X - SelectionInset,
				previewRect.Y - SelectionInset,
				previewRect.Width + SelectionInset * 2f,
				previewRect.Height + SelectionInset * 2f);
			var frameLayer = baseLayer + 3;

			if (SelectionNineSlice is { } slice)
			{
				batch.DrawNineSlice(SelectionTexture, slice, frameRect, frameLayer, ColorF.White);
			}
			else
			{
				batch.Draw(
					new RenderMetadata
					{
						Texture = SelectionTexture,
						Layer = frameLayer,
						Color = ColorF.White,
						Size = new Vector2(frameRect.Width, frameRect.Height),
					},
					frameRect.X,
					frameRect.Y);
			}
		}
	}

	private RectangleF ResolvePreviewRect()
	{
		var inset = ShowSelectionFrame ? SelectionInset : 0f;
		var availableWidth = MathF.Max(0f, Bounds.Width - inset * 2f);
		var availableHeight = MathF.Max(0f, Bounds.Height - inset * 2f);
		if (availableWidth <= 0f || availableHeight <= 0f) return RectangleF.Empty;

		var aspect = HasMap ? _gridWidth / (float)_gridHeight : 1f;
		var availableAspect = availableWidth / availableHeight;

		float width;
		float height;
		if (availableAspect > aspect)
		{
			height = availableHeight;
			width = height * aspect;
		}
		else
		{
			width = availableWidth;
			height = width / aspect;
		}

		return new RectangleF(
			MathF.Round(Bounds.X + (Bounds.Width - width) / 2f),
			MathF.Round(Bounds.Y + (Bounds.Height - height) / 2f),
			MathF.Round(width),
			MathF.Round(height));
	}

	private void BuildGrid(int mapWidth, int mapHeight, Func<int, int, ColorF> sampler)
	{
		_spans.Clear();

		var maxDim = Math.Max(mapWidth, mapHeight);
		var scale = maxDim > MaxGridDimension ? maxDim / (float)MaxGridDimension : 1f;
		_gridWidth = Math.Clamp((int)MathF.Ceiling(mapWidth / scale), 1, MaxGridDimension);
		_gridHeight = Math.Clamp((int)MathF.Ceiling(mapHeight / scale), 1, MaxGridDimension);

		for (var gy = 0; gy < _gridHeight; gy++)
		{
			var sy = Math.Clamp((int)(gy * scale), 0, mapHeight - 1);
			var runColor = sampler(0, sy);
			var runStart = 0;

			for (var gx = 1; gx < _gridWidth; gx++)
			{
				var sx = Math.Clamp((int)(gx * scale), 0, mapWidth - 1);
				var color = sampler(sx, sy);
				if (color == runColor) continue;

				_spans.Add(new Span(runStart, gy, gx - runStart, runColor));
				runStart = gx;
				runColor = color;
			}

			_spans.Add(new Span(runStart, gy, _gridWidth - runStart, runColor));
		}
	}

	private static ColorF SampleGameMapColor(GameMap map, int x, int y)
	{
		if (!map.TryGetTile(x, y, out var tile) || tile.IsEmpty) return _emptyColor;

		var alt = ((x + y) & 1) == 0;
		var terrainId = tile.Terrain?.Id ?? string.Empty;
		if (terrainId.Contains("water", StringComparison.OrdinalIgnoreCase))
			return alt ? _waterColorA : _waterColorB;

		if (tile.LocalId is >= 0 and <= 3)
			return alt ? _rockColorA : _rockColorB;

		return alt ? _groundColorA : _groundColorB;
	}

	private static ColorF SampleRawMapColor(ushort gid, int x, int y)
	{
		if (gid == Map.EmptyGid) return _emptyColor;

		var alt = ((x + y) & 1) == 0;
		if (gid == 6) return alt ? _waterColorA : _waterColorB;
		if (gid is >= 1 and <= 4) return alt ? _rockColorA : _rockColorB;
		return alt ? _groundColorA : _groundColorB;
	}

	private readonly record struct Span(int X, int Y, int Length, ColorF Color);
}
