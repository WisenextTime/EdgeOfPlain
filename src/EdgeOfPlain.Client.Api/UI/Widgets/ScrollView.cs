using System;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Api.UI.Layouts;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public sealed class ScrollView : UiElement
{
	private static readonly ColorF _fallbackTrackColor = new(16, 22, 30, 220);
	private static readonly ColorF _fallbackKnobColor = new(56, 76, 98, 255);

	private bool _layingOut;
	private bool _draggingThumb;
	private float _dragStartPointerY;
	private float _dragStartScrollOffset;
	private float _scrollOffset;
	private RectangleF _trackBounds;
	private RectangleF _knobBounds;

	public ScrollView()
	{
		ClipChildren = true;
		PointerBlockMode = PointerBlockMode.Consume;
	}

	public ScrollView(UiTheme theme) : this()
	{
		if (theme.TryGetSprite(UiThemeKeys.Textures.ScrollBackground, UiThemeKeys.NineSlices.ScrollBox, out var trackTex, out var trackSlice))
		{
			TrackTexture = trackTex;
			TrackNineSlice = trackSlice;
		}

		KnobTexture = theme.GetTexture(UiThemeKeys.Textures.ScrollKnob);
		KnobNineSlice = null;
	}

	public float ScrollOffset
	{
		get => _scrollOffset;
		set
		{
			var clamped = Math.Clamp(value, 0f, MaxScroll);
			if (MathF.Abs(clamped - _scrollOffset) < 0.001f) return;
			_scrollOffset = clamped;
			if (Bounds.Width > 0f || Bounds.Height > 0f) OnLayout();
		}
	}

	public float ScrollStep { get; set; } = 36f;

	public float ScrollbarWidth { get; set; } = 16f;

	public float ScrollbarSpacing { get; set; } = 6f;

	public float KnobHeight { get; set; } = 32f;

	public RectangleF KnobBounds => _knobBounds;

	public bool AutoHideScrollbar { get; set; }

	public float PaddingLeft { get; set; }

	public float PaddingTop { get; set; }

	public float PaddingRight { get; set; }

	public float PaddingBottom { get; set; }

	public float ContentHeight { get; private set; }

	public float ViewportHeight { get; private set; }

	public float MaxScroll => MathF.Max(0f, ContentHeight - ViewportHeight);

	public UPath TrackTexture { get; set; }

	public NineSlice? TrackNineSlice { get; set; }

	public UPath KnobTexture { get; set; }

	public NineSlice? KnobNineSlice { get; set; }

	public ColorF ScrollbarTint { get; set; } = ColorF.White;

	public void SetPadding(float all) => SetPadding(all, all, all, all);

	public void SetPadding(float horizontal, float vertical) => SetPadding(horizontal, vertical, horizontal, vertical);

	public void SetPadding(float left, float top, float right, float bottom)
	{
		PaddingLeft = left;
		PaddingTop = top;
		PaddingRight = right;
		PaddingBottom = bottom;
	}

	public void RefreshLayout()
	{
		if (Parent is { } parent)
			Layout(parent.Bounds);
		else
			OnLayout();
	}

	protected override bool CapturesPointer => _draggingThumb;

	protected override void OnLayout()
	{
		if (_layingOut) return;
		_layingOut = true;

		try
		{
			ViewportHeight = MathF.Max(0f, Bounds.Height - PaddingTop - PaddingBottom);
			var initialWidth = MathF.Max(0f, Bounds.Width - PaddingLeft - PaddingRight - (AutoHideScrollbar ? 0f : ScrollbarWidth + ScrollbarSpacing));
			var totalHeight = MeasureTotalContentHeight(initialWidth);

			var maxScroll = MathF.Max(0f, totalHeight - ViewportHeight);
			var showScrollbar = !AutoHideScrollbar || maxScroll > 0f;
			var scrollbarReserve = showScrollbar ? ScrollbarWidth + ScrollbarSpacing : 0f;
			var viewportWidth = MathF.Max(0f, Bounds.Width - PaddingLeft - PaddingRight - scrollbarReserve);

			if (MathF.Abs(viewportWidth - initialWidth) > 0.001f)
			{
				totalHeight = MeasureTotalContentHeight(viewportWidth);
				maxScroll = MathF.Max(0f, totalHeight - ViewportHeight);
			}

			ContentHeight = totalHeight;
			_scrollOffset = Math.Clamp(_scrollOffset, 0f, maxScroll);

			var cursorY = PaddingTop - _scrollOffset;
			foreach (var child in Children)
			{
				if (!child.Visible) continue;

				var childHeight = MeasureChildHeight(child, viewportWidth);
				child.SetAnchored(
					Vector2.Zero,
					new Vector2(PaddingLeft, cursorY),
					new Vector2(viewportWidth, childHeight));
				cursorY += childHeight;
			}

			if (showScrollbar && ScrollbarWidth > 0f && ViewportHeight > 0f)
			{
				var trackX = MathF.Round(Bounds.Right - PaddingRight - ScrollbarWidth);
				var trackY = MathF.Round(Bounds.Y + PaddingTop);
				var trackHeight = MathF.Round(ViewportHeight);
				_trackBounds = new RectangleF(trackX, trackY, ScrollbarWidth, trackHeight);

				var knobHeight = MathF.Min(KnobHeight, trackHeight);
				var travel = MathF.Max(0f, trackHeight - knobHeight);
				var progress = maxScroll > 0f ? _scrollOffset / maxScroll : 0f;
				var knobY = MathF.Round(trackY + travel * progress);
				_knobBounds = new RectangleF(trackX, knobY, ScrollbarWidth, knobHeight);
			}
			else
			{
				_trackBounds = RectangleF.Empty;
				_knobBounds = RectangleF.Empty;
			}
		}
		finally
		{
			_layingOut = false;
		}
	}

	protected override bool OnScroll(in PointerInput pointer)
	{
		if (MaxScroll <= 0f || pointer.ScrollDelta == 0f) return false;

		var next = Math.Clamp(_scrollOffset - pointer.ScrollDelta * ScrollStep, 0f, MaxScroll);
		if (MathF.Abs(next - _scrollOffset) < 0.001f) return false;

		_scrollOffset = next;
		OnLayout();
		return true;
	}

	protected override bool OnPointer(in PointerInput pointer)
	{
		if (_draggingThumb)
		{
			if (pointer.Released || !pointer.IsDown)
			{
				_draggingThumb = false;
				return true;
			}

			ApplyDrag(pointer.Position.Y);
			return true;
		}

		if (pointer.Pressed && MaxScroll > 0f && _trackBounds.Contains(pointer.Position.X, pointer.Position.Y))
		{
			if (!_knobBounds.Contains(pointer.Position.X, pointer.Position.Y))
			{
				var travel = MathF.Max(0f, _trackBounds.Height - _knobBounds.Height);
				if (travel > 0f)
				{
					var targetKnobTop = Math.Clamp(
						pointer.Position.Y - _knobBounds.Height / 2f - _trackBounds.Y,
						0f,
						travel);
					_scrollOffset = targetKnobTop / travel * MaxScroll;
					OnLayout();
				}
			}

			_draggingThumb = true;
			_dragStartPointerY = pointer.Position.Y;
			_dragStartScrollOffset = _scrollOffset;
			return true;
		}

		return IsHovered;
	}

	protected override void OnAfterDraw(ISpriteBatch batch)
	{
		if (_trackBounds.Width <= 0f || _trackBounds.Height <= 0f) return;

		var layer = (uint)(Layer + 2);
		DrawBar(batch, TrackTexture, TrackNineSlice, _trackBounds, layer, _fallbackTrackColor);
		DrawBar(batch, KnobTexture, KnobNineSlice, _knobBounds, layer + 1, _fallbackKnobColor);
	}

	private void ApplyDrag(float pointerY)
	{
		var travel = MathF.Max(0f, _trackBounds.Height - _knobBounds.Height);
		if (travel <= 0f || MaxScroll <= 0f) return;

		var deltaY = pointerY - _dragStartPointerY;
		var next = Math.Clamp(_dragStartScrollOffset + deltaY / travel * MaxScroll, 0f, MaxScroll);
		if (MathF.Abs(next - _scrollOffset) < 0.001f) return;

		_scrollOffset = next;
		OnLayout();
	}

	private float MeasureTotalContentHeight(float availableWidth)
	{
		var total = 0f;
		foreach (var child in Children)
		{
			if (!child.Visible) continue;
			total += MeasureChildHeight(child, availableWidth);
		}

		return total;
	}

	private static float MeasureChildHeight(UiElement child, float availableWidth)
	{
		if (child is LinearLayout layout) return layout.MeasureContentSize().Y;
		if (child is GridLayout grid) return grid.MeasureContentSize(availableWidth).Y;
		return child.Size.Y;
	}

	private void DrawBar(
		ISpriteBatch batch,
		UPath texture,
		NineSlice? nineSlice,
		RectangleF destination,
		uint layer,
		ColorF fallbackColor)
	{
		if (destination.Width <= 0f || destination.Height <= 0f) return;

		if (texture is { IsNull: false, IsEmpty: false })
		{
			if (nineSlice is { } slice)
			{
				batch.DrawNineSlice(
					PrepareDrawMetadata(layer, ScrollbarTint, texture: texture),
					slice,
					destination);
				return;
			}

			batch.Draw(
				PrepareDrawMetadata(layer, ScrollbarTint, new Vector2(destination.Width, destination.Height), texture: texture),
				destination.X,
				destination.Y);
			return;
		}

		batch.Draw(
			PrepareDrawMetadata(layer, fallbackColor, new Vector2(destination.Width, destination.Height)),
			destination.X,
			destination.Y);
	}
}
