using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.UI;

public readonly record struct PointerInput(Vector2 Position, bool IsDown, bool Pressed, bool Released);

public class UiElement
{
	private readonly List<UiElement> _children = [];

	public string Name { get; set; } = string.Empty;

	public UiElement? Parent { get; private set; }

	public IReadOnlyList<UiElement> Children => _children;

	public Vector2 AnchorMin
	{
		get => _anchorMin;
		set
		{
			_anchorMin = value;
			RefreshBounds();
		}
	}

	public Vector2 AnchorMax
	{
		get => _anchorMax;
		set
		{
			_anchorMax = value;
			RefreshBounds();
		}
	}

	public Vector2 OffsetMin
	{
		get => _offsetMin;
		set
		{
			_offsetMin = value;
			RefreshBounds();
		}
	}

	public Vector2 OffsetMax
	{
		get => _offsetMax;
		set
		{
			_offsetMax = value;
			RefreshBounds();
		}
	}

	public Vector2 Pivot
	{
		get => _pivot;
		set
		{
			_pivot = value;
			RefreshBounds();
		}
	}

	public RectangleF Bounds { get; private set; }

	public bool Visible { get; set; } = true;

	public bool Enabled { get; set; } = true;

	public bool IsHovered { get; private set; }

	public int Layer { get; set; }

	public bool ClipChildren { get; set; }

	public UPath BackgroundTexture { get; set; }

	public NineSlice? BackgroundNineSlice { get; set; }

	public ColorF BackgroundTint { get; set; } = ColorF.White;

	public Vector2 Position => new(Bounds.X, Bounds.Y);

	public Vector2 Size
	{
		get => new(Bounds.Width, Bounds.Height);
		set => SetSize(value);
	}

	private HorizontalAlignment? _horizontalAlignment;
	private VerticalAlignment? _verticalAlignment;
	private Vector2 _alignmentMargin;
	private Vector2? _alignmentSize;

	private Vector2 _anchorMin;
	private Vector2 _anchorMax;
	private Vector2 _offsetMin;
	private Vector2 _offsetMax;
	private Vector2 _pivot;
	private bool _refreshSuspended;

	private void RefreshBounds()
	{
		if (_refreshSuspended) return;

		if (Parent is { } parent) Bounds = ResolveBounds(parent.Bounds);
	}

	private void SuspendRefresh() => _refreshSuspended = true;

	private void ResumeRefresh()
	{
		_refreshSuspended = false;
		RefreshBounds();
	}

	protected virtual bool CapturesPointer => false;

	public void Add(UiElement child)
	{
		ArgumentNullException.ThrowIfNull(child);

		if (child == this)
			throw new ArgumentException("An element cannot be its own child.", nameof(child));

		child.Parent?._children.Remove(child);
		child.Parent = this;
		_children.Add(child);

		if (Bounds.Width > 0f || Bounds.Height > 0f) child.Layout(Bounds);
	}

	public bool Remove(UiElement child)
	{
		ArgumentNullException.ThrowIfNull(child);

		if (!_children.Remove(child)) return false;

		child.Parent = null;

		return true;
	}

	public void Clear()
	{
		foreach (var child in _children) Remove(child);

		_children.Clear();
	}

	public void SetAnchors(Vector2 min, Vector2 max)
	{
		SuspendRefresh();

		try
		{
			AnchorMin = min;
			AnchorMax = max;
		}
		finally
		{
			ResumeRefresh();
		}
	}

	public void SetOffsets(Vector2 min, Vector2 max)
	{
		SuspendRefresh();

		try
		{
			OffsetMin = min;
			OffsetMax = max;
		}
		finally
		{
			ResumeRefresh();
		}
	}

	public void SetAnchored(Vector2 anchor, Vector2 position, Vector2 size, Vector2? pivot = null)
	{
		var resolvedPivot = pivot ?? Vector2.Zero;

		SuspendRefresh();

		try
		{
			AnchorMin = anchor;
			AnchorMax = anchor;
			Pivot = resolvedPivot;
			OffsetMin = position - size * resolvedPivot;
			OffsetMax = OffsetMin + size;
		}
		finally
		{
			ResumeRefresh();
		}
	}

	public void SetStretch(Vector2 margin)
	{
		SetAnchors(Vector2.Zero, Vector2.One);
		SetOffsets(margin, -margin);
	}

	public void SetSize(Vector2 size)
	{
		if (!float.IsFinite(size.X) || !float.IsFinite(size.Y))
		{
			throw new ArgumentOutOfRangeException(nameof(size), size, "Size must be finite.");
		}

		if (size.X < 0f || size.Y < 0f)
		{
			throw new ArgumentOutOfRangeException(nameof(size), size, "Size must be non-negative.");
		}

		var currentSize = AnchorMin == AnchorMax ? OffsetMax - OffsetMin : Size;

		SuspendRefresh();

		try
		{
			if (AnchorMin != AnchorMax) SetAnchors(AnchorMin, AnchorMin);

			OffsetMin += (currentSize - size) * Pivot;
			OffsetMax = OffsetMin + size;
		}
		finally
		{
			ResumeRefresh();
		}
	}

	public void SetAligned(
		HorizontalAlignment horizontal,
		VerticalAlignment vertical,
		Vector2? size = null,
		Vector2? margin = null)
	{
		if (!Enum.IsDefined(horizontal))
		{
			throw new ArgumentOutOfRangeException(
				nameof(horizontal), horizontal, "Unknown horizontal alignment.");
		}

		if (!Enum.IsDefined(vertical))
		{
			throw new ArgumentOutOfRangeException(nameof(vertical), vertical, "Unknown vertical alignment.");
		}

		_horizontalAlignment = horizontal;
		_verticalAlignment = vertical;
		_alignmentSize = size;
		_alignmentMargin = margin ?? Vector2.Zero;

		ResolveAlignment(size ?? KnownContentSize());
	}
	protected virtual Vector2? GetContentSize(ISpriteBatch batch) => Size;

	protected void ResolveAlignment(Vector2 contentSize)
	{
		ApplyAlignment(contentSize);

		if (Parent is { } parent) Bounds = ResolveBounds(parent.Bounds);
	}

	private void UpdateAutoAlignment(ISpriteBatch batch)
	{
		if (_horizontalAlignment is null || _alignmentSize is not null) return;

		if (GetContentSize(batch) is { } contentSize) ResolveAlignment(contentSize);
	}

	private Vector2 KnownContentSize()
	{
		if (Size.X > 0f || Size.Y > 0f) return Size;

		if (AnchorMin == AnchorMax) return OffsetMax - OffsetMin;

		return Size;
	}

	private void ApplyAlignment(Vector2 size)
	{
		var horizontal = _horizontalAlignment!.Value;
		var vertical = _verticalAlignment!.Value;
		var anchor = new Vector2(AnchorFactor(horizontal), AnchorFactor(vertical));
		var offset = new Vector2(
			EdgeOffset(horizontal, _alignmentMargin.X, size.X),
			EdgeOffset(vertical, _alignmentMargin.Y, size.Y));

		SuspendRefresh();

		try
		{
			AnchorMin = anchor;
			AnchorMax = anchor;
			Pivot = anchor;
			OffsetMin = offset;
			OffsetMax = offset + size;
		}
		finally
		{
			ResumeRefresh();
		}
	}

	private static float AnchorFactor(HorizontalAlignment alignment) => alignment switch
	{
		HorizontalAlignment.Left => 0f,
		HorizontalAlignment.Center => 0.5f,
		HorizontalAlignment.Right => 1f,
		_ => throw new ArgumentOutOfRangeException(
			nameof(alignment), alignment, "Unknown horizontal alignment."),
	};

	private static float AnchorFactor(VerticalAlignment alignment) => alignment switch
	{
		VerticalAlignment.Top => 0f,
		VerticalAlignment.Center => 0.5f,
		VerticalAlignment.Bottom => 1f,
		_ => throw new ArgumentOutOfRangeException(
			nameof(alignment), alignment, "Unknown vertical alignment."),
	};

	private static float EdgeOffset(HorizontalAlignment alignment, float margin, float size) =>
		alignment switch
		{
			HorizontalAlignment.Left => margin,
			HorizontalAlignment.Center => margin - size / 2f,
			HorizontalAlignment.Right => -margin - size,
			_ => throw new ArgumentOutOfRangeException(
				nameof(alignment), alignment, "Unknown horizontal alignment."),
		};

	private static float EdgeOffset(VerticalAlignment alignment, float margin, float size) =>
		alignment switch
		{
			VerticalAlignment.Top => margin,
			VerticalAlignment.Center => margin - size / 2f,
			VerticalAlignment.Bottom => -margin - size,
			_ => throw new ArgumentOutOfRangeException(
				nameof(alignment), alignment, "Unknown vertical alignment."),
		};

	public void Layout(Vector2 viewport) => Layout(new RectangleF(0f, 0f, viewport.X, viewport.Y));

	public UiElement? Find(string name)
	{
		if (string.Equals(Name, name, StringComparison.Ordinal)) return this;

		foreach (var child in _children)
			if (child.Find(name) is { } found)
				return found;

		return null;
	}

	public TElement? Find<TElement>(string name) where TElement : UiElement => Find(name) as TElement;

	public void Layout(RectangleF parentBounds)
	{
		if (!Visible) return;

		Bounds = ResolveBounds(parentBounds);

		foreach (var child in _children) child.Layout(Bounds);

		OnLayout();
	}

	public bool Contains(Vector2 point) => Bounds.Contains(point.X, point.Y);

	public bool Update(in PointerInput pointer)
	{
		ResetHover();

		return Dispatch(pointer);
	}

	public void Draw(ISpriteBatch batch)
	{
		ArgumentNullException.ThrowIfNull(batch);

		if (!Visible) return;

		UpdateAutoAlignment(batch);

		DrawBackground(batch);

		OnDraw(batch);

		if (_children.Count == 0) return;

		if (ClipChildren) batch.PushClip(Bounds);

		try
		{
			foreach (var child in _children) child.Draw(batch);
		}
		finally
		{
			if (ClipChildren) batch.PopClip();
		}
	}

	protected virtual void OnLayout()
	{
	}

	protected virtual void DrawBackground(ISpriteBatch batch)
	{
		if (BackgroundTexture.IsNull || BackgroundTexture.IsEmpty) return;

		if (BackgroundNineSlice is { } slice)
		{
			batch.DrawNineSlice(BackgroundTexture, slice, Bounds, (uint)Layer, BackgroundTint);

			return;
		}

		batch.Draw(
			new RenderMetadata
			{
				Texture = BackgroundTexture,
				Layer = (uint)Layer,
				Color = BackgroundTint,
				Size = Size,
			},
			Bounds.X,
			Bounds.Y);
	}

	protected virtual void OnDraw(ISpriteBatch batch)
	{
	}

	protected virtual bool OnPointer(in PointerInput pointer) => false;

	private void ResetHover()
	{
		IsHovered = false;

		foreach (var child in _children) child.ResetHover();
	}

	private bool Dispatch(in PointerInput pointer)
	{
		if (!Visible) return false;

		for (var index = _children.Count - 1; index >= 0; index--)
		{
			if (_children[index].Dispatch(pointer)) return true;
		}

		IsHovered = Enabled && Contains(pointer.Position);

		if (!IsHovered && !CapturesPointer) return false;

		return OnPointer(pointer);
	}

	private RectangleF ResolveBounds(RectangleF parentBounds)
	{
		var anchorMin = new Vector2(
			parentBounds.X + parentBounds.Width * AnchorMin.X,
			parentBounds.Y + parentBounds.Height * AnchorMin.Y);
		var anchorMax = new Vector2(
			parentBounds.X + parentBounds.Width * AnchorMax.X,
			parentBounds.Y + parentBounds.Height * AnchorMax.Y);

		var leftEdge = MathF.Round(anchorMin.X + OffsetMin.X);
		var topEdge = MathF.Round(anchorMin.Y + OffsetMin.Y);
		var rightEdge = MathF.Round(anchorMax.X + OffsetMax.X);
		var bottomEdge = MathF.Round(anchorMax.Y + OffsetMax.Y);

		return new RectangleF(
			leftEdge,
			topEdge,
			MathF.Max(0f, rightEdge - leftEdge),
			MathF.Max(0f, bottomEdge - topEdge));
	}
}