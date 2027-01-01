using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI;

public readonly record struct PointerInput(
	Vector2 Position,
	bool IsDown,
	bool Pressed,
	bool Released,
	float ScrollDelta = 0f);

public enum PointerBlockMode
{
	None,
	Consume,
	Unhandled,
}

public enum PointerResult
{
	Pass,
	Unhandled,
	Handled,
}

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

	public bool Visible
	{
		get;
		set
		{
			if (field == value) return;
			field = value;

			if (field && Parent is { } parent && (parent.Bounds.Width > 0f || parent.Bounds.Height > 0f))
				Layout(parent.Bounds);
		}
	} = true;

	public bool Enabled { get; set; } = true;

	public string? Tooltip { get; set; }

	public PointerBlockMode PointerBlockMode { get; set; } = PointerBlockMode.None;

	public bool BlockPointer
	{
		get => PointerBlockMode != PointerBlockMode.None;
		set
		{
			if (value)
			{
				if (PointerBlockMode == PointerBlockMode.None)
					PointerBlockMode = PointerBlockMode.Consume;
			}
			else
			{
				PointerBlockMode = PointerBlockMode.None;
			}
		}
	}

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

	protected readonly RenderMetadata DrawMetadata = new();

	protected RenderMetadata PrepareDrawMetadata(
		uint layer,
		ColorF color,
		Vector2? size = null,
		UPath? texture = null,
		Rectangle? source = null,
		Vector2? scale = null)
	{
		DrawMetadata.Texture = texture;
		DrawMetadata.Shader = null;
		DrawMetadata.Layer = layer;
		DrawMetadata.Color = color;
		DrawMetadata.Source = source;
		DrawMetadata.Animation = null;
		DrawMetadata.AnimationTime = 0f;
		DrawMetadata.NineSlice = null;
		DrawMetadata.Size = size;
		DrawMetadata.Scale = scale ?? Vector2.One;
		DrawMetadata.Rotation = 0f;
		DrawMetadata.Origin = Vector2.Zero;
		return DrawMetadata;
	}

	protected bool HasAlignment => _horizontalAlignment is not null;

	protected bool HasExplicitAlignmentSize => _alignmentSize is not null;

	private void ClearAlignment()
	{
		_horizontalAlignment = null;
		_verticalAlignment = null;
		_alignmentSize = null;
	}

	private void RefreshBounds()
	{
		if (_refreshSuspended) return;

		if (Parent is { } parent) Layout(parent.Bounds);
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

	public void Add(params ReadOnlySpan<UiElement> children)
	{
		foreach (var child in children) Add(child);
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
		foreach (var child in _children) child.Parent = null;

		_children.Clear();
		OnCleared();
	}

	public void SetAnchors(Vector2 min, Vector2 max)
	{
		ClearAlignment();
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

		ClearAlignment();
		SuspendRefresh();

		try
		{
			_anchorMin = anchor;
			_anchorMax = anchor;
			_pivot = resolvedPivot;
			_offsetMin = position - size * resolvedPivot;
			_offsetMax = _offsetMin + size;
		}
		finally
		{
			ResumeRefresh();
		}
	}

	public void SetStretch(Vector2 margin)
	{
		ClearAlignment();
		SuspendRefresh();

		try
		{
			_anchorMin = Vector2.Zero;
			_anchorMax = Vector2.One;
			_offsetMin = margin;
			_offsetMax = -margin;
		}
		finally
		{
			ResumeRefresh();
		}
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

		if (_horizontalAlignment is not null)
		{
			_alignmentSize = size;
			ApplyAlignment(size);
			return;
		}

		var currentSize = AnchorMin == AnchorMax ? OffsetMax - OffsetMin : Size;

		SuspendRefresh();

		try
		{
			if (AnchorMin != AnchorMax) _anchorMax = _anchorMin;

			_offsetMin += (currentSize - size) * _pivot;
			_offsetMax = _offsetMin + size;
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
		var offsetMax = offset + size;

		if (_anchorMin == anchor &&
		    _anchorMax == anchor &&
		    _pivot == anchor &&
		    _offsetMin == offset &&
		    _offsetMax == offsetMax)
			return;

		SuspendRefresh();

		try
		{
			_anchorMin = anchor;
			_anchorMax = anchor;
			_pivot = anchor;
			_offsetMin = offset;
			_offsetMax = offsetMax;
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

	public bool Update(in PointerInput pointer) => DispatchPointer(pointer) != PointerResult.Pass;

	public PointerResult DispatchPointer(in PointerInput pointer)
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

		if (_children.Count > 0)
		{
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

		OnAfterDraw(batch);
	}

	protected virtual void OnLayout()
	{
	}

	protected virtual void DrawBackground(ISpriteBatch batch)
	{
		if (BackgroundTexture.IsNull || BackgroundTexture.IsEmpty) return;

		if (BackgroundNineSlice is { } slice)
		{
			batch.DrawNineSlice(
				PrepareDrawMetadata((uint)Layer, BackgroundTint, texture: BackgroundTexture),
				slice,
				Bounds);

			return;
		}

		batch.Draw(
			PrepareDrawMetadata((uint)Layer, BackgroundTint, size: Size, texture: BackgroundTexture),
			Bounds.X,
			Bounds.Y);
	}

	protected virtual void OnDraw(ISpriteBatch batch)
	{
	}

	protected virtual void OnAfterDraw(ISpriteBatch batch)
	{
	}

	protected virtual void OnCleared()
	{
	}

	protected virtual bool OnPointer(in PointerInput pointer) => false;

	protected virtual bool OnScroll(in PointerInput pointer) => false;

	protected virtual PointerResult HandlePointer(in PointerInput pointer)
	{
		if (OnPointer(pointer)) return PointerResult.Handled;

		return ResolvePointerBlock();
	}

	private PointerResult ResolvePointerBlock() => PointerBlockMode switch
	{
		PointerBlockMode.Consume => PointerResult.Handled,
		PointerBlockMode.Unhandled => PointerResult.Unhandled,
		_ => PointerResult.Pass,
	};

	internal UiElement? FindTooltipTarget(Vector2 point)
	{
		TryFindTooltipTarget(point, out var target);
		return target;
	}

	private bool TryFindTooltipTarget(Vector2 point, out UiElement? target)
	{
		target = null;

		if (!Visible) return false;

		if (ClipChildren && !Contains(point)) return false;

		for (var index = _children.Count - 1; index >= 0; index--)
		{
			if (_children[index].TryFindTooltipTarget(point, out var childTarget))
			{
				target = childTarget;
				return true;
			}
		}

		if (!Contains(point)) return false;

		if (!string.IsNullOrWhiteSpace(Tooltip))
		{
			target = this;
			return true;
		}

		return PointerBlockMode != PointerBlockMode.None;
	}

	internal UiRoot? FindRoot()
	{
		for (var current = this; current is not null; current = current.Parent)
			if (current is UiRoot root) return root;
		return null;
	}

	internal void ClearHover() => ResetHover();

	private void ResetHover()
	{
		IsHovered = false;

		foreach (var child in _children) child.ResetHover();
	}

	internal bool DispatchScroll(in PointerInput pointer)
	{
		if (!Visible) return false;

		if (ClipChildren && !Contains(pointer.Position)) return false;

		for (var index = _children.Count - 1; index >= 0; index--)
		{
			if (_children[index].DispatchScroll(pointer)) return true;
		}

		return Enabled && Contains(pointer.Position) && OnScroll(pointer);
	}

	private bool HasCapturingDescendant()
	{
		for (var index = _children.Count - 1; index >= 0; index--)
		{
			var child = _children[index];
			if (!child.Visible) continue;
			if (child.CapturesPointer || child.HasCapturingDescendant()) return true;
		}

		return false;
	}

	private PointerResult Dispatch(in PointerInput pointer)
	{
		if (!Visible) return PointerResult.Pass;

		var dispatchChildren = !ClipChildren || Contains(pointer.Position) || HasCapturingDescendant();
		if (dispatchChildren)
		{
			for (var index = _children.Count - 1; index >= 0; index--)
			{
				var childResult = _children[index].Dispatch(pointer);
				if (childResult != PointerResult.Pass) return childResult;
			}
		}

		var contains = Contains(pointer.Position);
		IsHovered = Enabled && contains;

		if (!Enabled)
		{
			if (CapturesPointer) HandlePointer(pointer);
			return contains ? ResolvePointerBlock() : PointerResult.Pass;
		}

		if (!IsHovered && !CapturesPointer) return PointerResult.Pass;

		return HandlePointer(pointer);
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