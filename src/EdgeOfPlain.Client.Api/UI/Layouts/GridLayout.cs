using System;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Api.UI.Layouts;

public sealed class GridLayout() : UiElement
{
	private bool _layingOut;
	private int _columns;
	private int _rows;
	private Vector2 _cellSize;
	private float _spacingX = 8f;
	private float _spacingY = 8f;

	public GridLayout(int columns) : this()
	{
		Columns = columns;
	}

	public int Columns
	{
		get => _columns;
		set
		{
			if (value < 0)
				throw new ArgumentOutOfRangeException(nameof(value), value, "Columns must be non-negative.");
			_columns = value;
		}
	}

	public int Rows
	{
		get => _rows;
		set
		{
			if (value < 0)
				throw new ArgumentOutOfRangeException(nameof(value), value, "Rows must be non-negative.");
			_rows = value;
		}
	}

	public Vector2 CellSize
	{
		get => _cellSize;
		set
		{
			if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || value.X < 0f || value.Y < 0f)
				throw new ArgumentOutOfRangeException(nameof(value), value, "CellSize must be finite and non-negative.");
			_cellSize = value;
		}
	}

	public float SpacingX
	{
		get => _spacingX;
		set
		{
			if (!float.IsFinite(value) || value < 0f)
				throw new ArgumentOutOfRangeException(nameof(value), value, "SpacingX must be finite and non-negative.");
			_spacingX = value;
		}
	}

	public float SpacingY
	{
		get => _spacingY;
		set
		{
			if (!float.IsFinite(value) || value < 0f)
				throw new ArgumentOutOfRangeException(nameof(value), value, "SpacingY must be finite and non-negative.");
			_spacingY = value;
		}
	}

	public Vector2 Spacing
	{
		get => new(_spacingX, _spacingY);
		set
		{
			if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || value.X < 0f || value.Y < 0f)
				throw new ArgumentOutOfRangeException(nameof(value), value, "Spacing must be finite and non-negative.");
			_spacingX = value.X;
			_spacingY = value.Y;
		}
	}

	public float PaddingLeft { get; set; }

	public float PaddingTop { get; set; }

	public float PaddingRight { get; set; }

	public float PaddingBottom { get; set; }

	public LayoutDirection FlowDirection { get; set; } = LayoutDirection.Horizontal;

	public bool StretchChildren { get; set; } = true;

	public HorizontalAlignment ContentHorizontalAlignment { get; set; } = HorizontalAlignment.Left;

	public VerticalAlignment ContentVerticalAlignment { get; set; } = VerticalAlignment.Top;

	public HorizontalAlignment CellHorizontalAlignment { get; set; } = HorizontalAlignment.Center;

	public VerticalAlignment CellVerticalAlignment { get; set; } = VerticalAlignment.Center;

	public bool FitContent { get; set; }

	public void SetPadding(float all) => SetPadding(all, all, all, all);

	public void SetPadding(float horizontal, float vertical) => SetPadding(horizontal, vertical, horizontal, vertical);

	public void SetPadding(float left, float top, float right, float bottom)
	{
		PaddingLeft = left;
		PaddingTop = top;
		PaddingRight = right;
		PaddingBottom = bottom;
	}

	public Vector2 MeasureContentSize() => MeasureContentSize(Bounds.Width, Bounds.Height);

	public Vector2 MeasureContentSize(float availableWidth, float availableHeight = 0f)
	{
		var innerWidth = MathF.Max(0f, availableWidth - PaddingLeft - PaddingRight);
		var innerHeight = MathF.Max(0f, availableHeight - PaddingTop - PaddingBottom);
		var metrics = ResolveGridMetrics(innerWidth, innerHeight);
		return new Vector2(
			MathF.Max(0f, metrics.BlockWidth + PaddingLeft + PaddingRight),
			MathF.Max(0f, metrics.BlockHeight + PaddingTop + PaddingBottom));
	}

	protected override Vector2? GetContentSize(ISpriteBatch batch)
		=> FitContent || (HasAlignment && !HasExplicitAlignmentSize)
			? MeasureContentSize()
			: base.GetContentSize(batch);

	protected override void OnLayout()
	{
		if (_layingOut) return;

		_layingOut = true;
		try
		{
			if (HasAlignment && !HasExplicitAlignmentSize)
			{
				ResolveAlignment(MeasureContentSize());
			}
			else if (FitContent && !HasAlignment && AnchorMin == AnchorMax)
			{
				SetSize(MeasureContentSize());
			}

			var contentLeft = Bounds.X + PaddingLeft;
			var contentTop = Bounds.Y + PaddingTop;
			var contentWidth = MathF.Max(0f, Bounds.Width - PaddingLeft - PaddingRight);
			var contentHeight = MathF.Max(0f, Bounds.Height - PaddingTop - PaddingBottom);

			var metrics = ResolveGridMetrics(contentWidth, contentHeight);
			if (metrics.VisibleCount == 0) return;

			var originX = ContentHorizontalAlignment switch
			{
				HorizontalAlignment.Center => contentLeft + (contentWidth - metrics.BlockWidth) / 2f,
				HorizontalAlignment.Right => contentLeft + contentWidth - metrics.BlockWidth,
				_ => contentLeft,
			};

			var originY = ContentVerticalAlignment switch
			{
				VerticalAlignment.Center => contentTop + (contentHeight - metrics.BlockHeight) / 2f,
				VerticalAlignment.Bottom => contentTop + contentHeight - metrics.BlockHeight,
				_ => contentTop,
			};

			var horizontal = FlowDirection == LayoutDirection.Horizontal;
			var index = 0;

			for (var i = 0; i < Children.Count; i++)
			{
				var child = Children[i];
				if (!child.Visible) continue;

				var col = horizontal ? index % metrics.Columns : index / metrics.Rows;
				var row = horizontal ? index / metrics.Columns : index % metrics.Rows;

				var cellX = originX + col * (metrics.CellWidth + _spacingX);
				var cellY = originY + row * (metrics.CellHeight + _spacingY);

				float width;
				float height;
				float x;
				float y;

				if (StretchChildren)
				{
					width = metrics.CellWidth;
					height = metrics.CellHeight;
					x = cellX;
					y = cellY;
				}
				else
				{
					var childSize = GetChildPreferredSize(child);
					width = childSize.X;
					height = childSize.Y;

					x = CellHorizontalAlignment switch
					{
						HorizontalAlignment.Center => cellX + (metrics.CellWidth - width) / 2f,
						HorizontalAlignment.Right => cellX + metrics.CellWidth - width,
						_ => cellX,
					};

					y = CellVerticalAlignment switch
					{
						VerticalAlignment.Center => cellY + (metrics.CellHeight - height) / 2f,
						VerticalAlignment.Bottom => cellY + metrics.CellHeight - height,
						_ => cellY,
					};
				}

				child.SetAnchored(Vector2.Zero, new Vector2(x - Bounds.X, y - Bounds.Y), new Vector2(width, height));
				index++;
			}
		}
		finally
		{
			_layingOut = false;
		}
	}

	private GridMetrics ResolveGridMetrics(float contentWidth, float contentHeight)
	{
		var visibleCount = 0;
		var maxChildW = 0f;
		var maxChildH = 0f;

		for (var i = 0; i < Children.Count; i++)
		{
			var child = Children[i];
			if (!child.Visible) continue;

			var childSize = GetChildPreferredSize(child);
			if (childSize.X > maxChildW) maxChildW = childSize.X;
			if (childSize.Y > maxChildH) maxChildH = childSize.Y;
			visibleCount++;
		}

		if (visibleCount == 0) return default;

		var horizontal = FlowDirection == LayoutDirection.Horizontal;
		int cols;
		int rows;
		float cellW;
		float cellH;

		if (_columns > 0 && _rows > 0)
		{
			if (horizontal)
			{
				cols = _columns;
				var actualRows = (visibleCount + cols - 1) / cols;
				rows = Math.Max(_rows, actualRows);
			}
			else
			{
				rows = _rows;
				var actualCols = (visibleCount + rows - 1) / rows;
				cols = Math.Max(_columns, actualCols);
			}

			cellW = _cellSize.X > 0f
				? _cellSize.X
				: contentWidth > 0f ? MathF.Max(0f, (contentWidth - _spacingX * (cols - 1)) / cols) : maxChildW;
			cellH = _cellSize.Y > 0f
				? _cellSize.Y
				: contentHeight > 0f ? MathF.Max(0f, (contentHeight - _spacingY * (rows - 1)) / rows) : maxChildH;
		}
		else if (_columns > 0)
		{
			cols = _columns;
			rows = (visibleCount + cols - 1) / cols;
			cellW = _cellSize.X > 0f
				? _cellSize.X
				: contentWidth > 0f ? MathF.Max(0f, (contentWidth - _spacingX * (cols - 1)) / cols) : maxChildW;
			cellH = _cellSize.Y > 0f ? _cellSize.Y : maxChildH;
		}
		else if (_rows > 0)
		{
			rows = _rows;
			cols = (visibleCount + rows - 1) / rows;
			cellW = _cellSize.X > 0f ? _cellSize.X : maxChildW;
			cellH = _cellSize.Y > 0f
				? _cellSize.Y
				: contentHeight > 0f ? MathF.Max(0f, (contentHeight - _spacingY * (rows - 1)) / rows) : maxChildH;
		}
		else
		{
			cellW = _cellSize.X > 0f ? _cellSize.X : maxChildW;
			cellH = _cellSize.Y > 0f ? _cellSize.Y : maxChildH;

			if (horizontal)
			{
				cols = contentWidth > 0f && cellW > 0f
					? Math.Max(1, (int)MathF.Floor((contentWidth + _spacingX) / (cellW + _spacingX)))
					: visibleCount;
				rows = (visibleCount + cols - 1) / cols;
			}
			else
			{
				rows = contentHeight > 0f && cellH > 0f
					? Math.Max(1, (int)MathF.Floor((contentHeight + _spacingY) / (cellH + _spacingY)))
					: visibleCount;
				cols = (visibleCount + rows - 1) / rows;
			}
		}

		var usedCols = horizontal ? Math.Min(cols, visibleCount) : (visibleCount + rows - 1) / rows;
		var usedRows = horizontal ? (visibleCount + cols - 1) / cols : Math.Min(rows, visibleCount);

		var layoutCols = _cellSize.X <= 0f && _columns > 0 ? cols : usedCols;
		var layoutRows = _cellSize.Y <= 0f && _rows > 0 ? rows : usedRows;

		var blockWidth = layoutCols > 0 ? layoutCols * cellW + (layoutCols - 1) * _spacingX : 0f;
		var blockHeight = layoutRows > 0 ? layoutRows * cellH + (layoutRows - 1) * _spacingY : 0f;

		return new GridMetrics(visibleCount, cols, rows, cellW, cellH, blockWidth, blockHeight);
	}

	private static Vector2 GetChildPreferredSize(UiElement child)
	{
		var size = child.Size;
		if (size is { X: 0f, Y: 0f } && child.AnchorMin == child.AnchorMax)
			size = child.OffsetMax - child.OffsetMin;
		return size;
	}

	private readonly record struct GridMetrics(
		int VisibleCount,
		int Columns,
		int Rows,
		float CellWidth,
		float CellHeight,
		float BlockWidth,
		float BlockHeight);
}
