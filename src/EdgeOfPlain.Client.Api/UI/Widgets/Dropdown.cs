using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Api.Rendering;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public readonly record struct DropdownItem(string Text, object? Value = null, bool Enabled = true);

public sealed class Dropdown : UiElement, IUiPopupOverlay
{
	public static readonly Vector2 DefaultSize = new(180f, 36f);

	private readonly List<DropdownItem> _items = [];
	private int _selectedIndex = -1;
	private int? _pendingSelectedIndex;
	private int _hoveredIndex = -1;
	private int _pressedItemIndex = -1;
	private bool _isOpen;
	private bool _buttonPressed;
	private bool _draggingScrollbar;
	private float _dragStartPointerY;
	private float _dragStartScrollOffset;
	private float _popupScrollOffset;
	private RectangleF _lastPopupBounds;

	public Dropdown()
	{
		PointerBlockMode = PointerBlockMode.Consume;
		SetSize(DefaultSize);
	}

	public Dropdown(UiTheme theme) : this()
	{
		NormalTexture = theme.GetTexture(UiThemeKeys.Textures.ButtonNormal);
		HoverTexture = theme.GetTexture(UiThemeKeys.Textures.ButtonHover);
		PressedTexture = theme.GetTexture(UiThemeKeys.Textures.ButtonPressed);
		DisableTexture = theme.GetTexture(UiThemeKeys.Textures.ButtonDisable);
		if (NormalTexture is { IsNull: false, IsEmpty: false })
			ButtonNineSlice = theme.GetNineSlice(UiThemeKeys.NineSlices.Button);

		ArrowDownTexture = theme.GetTexture(UiThemeKeys.Textures.ArrowDown);
		ArrowUpTexture = theme.GetTexture(UiThemeKeys.Textures.ArrowUp);

		if (theme.TryGetSprite(UiThemeKeys.Textures.Panel, UiThemeKeys.NineSlices.Panel, out var popupTex, out var popupSlice))
		{
			PopupBackgroundTexture = popupTex;
			PopupBackgroundNineSlice = popupSlice;
		}

		if (theme.TryGetSprite(UiThemeKeys.Textures.ScrollBackground, UiThemeKeys.NineSlices.ScrollBox, out var trackTex, out var trackSlice))
		{
			ScrollTrackTexture = trackTex;
			ScrollTrackNineSlice = trackSlice;
		}

		ScrollKnobTexture = theme.GetTexture(UiThemeKeys.Textures.ScrollKnob);
		ScrollKnobNineSlice = null;
	}

	public IReadOnlyList<DropdownItem> Items => _items;

	public int SelectedIndex
	{
		get => _selectedIndex;
		set
		{
			ValidateSelectedIndex(value);
			_pendingSelectedIndex = null;
			if (_selectedIndex == value) return;
			_selectedIndex = value;
			SelectionChanged?.Invoke(this, _selectedIndex);
		}
	}

	public DropdownItem? SelectedItem
		=> _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

	public string? SelectedText => SelectedItem?.Text;

	public object? SelectedValue => SelectedItem?.Value;

	public bool IsOpen => _isOpen;

	public RectangleF PopupBounds => _lastPopupBounds;

	public event Action<Dropdown, int>? SelectionChanged;

	public event Action<Dropdown, bool>? OpenStateChanged;

	public string PlaceholderText { get; set; } = string.Empty;

	public int TextSize { get; set; } = 18;

	public ColorF TextColor { get; set; } = ColorF.White;

	public ColorF PlaceholderColor { get; set; } = new(143, 164, 188, 255);

	public ColorF DisabledTextColor { get; set; } = new(128, 136, 148, 255);

	public ColorF SelectedItemColor { get; set; } = new(60, 211, 255, 255);

	public TextOutline TextOutline { get; set; } = TextOutline.None;

	public TextAlignment TextAlignment { get; set; } = TextAlignment.Left;

	public float ItemHeight { get; set; } = 34f;

	public int MaxVisibleItems { get; set; } = 6;

	public float PopupSpacing { get; set; } = 2f;

	public float PopupPadding { get; set; } = 6f;

	public int PopupLayer { get; set; } = 5000;

	public Vector2 ArrowSize { get; set; } = new(16f, 16f);

	public float ScrollbarWidth { get; set; } = 16f;

	public float ScrollbarKnobHeight { get; set; } = 32f;

	public float ScrollbarSpacing { get; set; } = 4f;

	public UPath NormalTexture { get; set; }

	public UPath HoverTexture { get; set; }

	public UPath PressedTexture { get; set; }

	public UPath DisableTexture { get; set; }

	public NineSlice? ButtonNineSlice { get; set; }

	public ColorF ButtonTint { get; set; } = ColorF.White;

	public UPath ArrowDownTexture { get; set; }

	public UPath ArrowUpTexture { get; set; }

	public UPath PopupBackgroundTexture { get; set; }

	public NineSlice? PopupBackgroundNineSlice { get; set; }

	public ColorF PopupTint { get; set; } = ColorF.White;

	public UPath ScrollTrackTexture { get; set; }

	public NineSlice? ScrollTrackNineSlice { get; set; }

	public UPath ScrollKnobTexture { get; set; }

	public NineSlice? ScrollKnobNineSlice { get; set; }

	public ColorF ScrollbarTint { get; set; } = ColorF.White;

	public ColorF ItemHoverColor { get; set; } = new(46, 68, 92, 235);

	public ColorF ItemSelectedColor { get; set; } = new(32, 54, 78, 245);

	public ColorF PopupFallbackFill { get; set; } = new(22, 30, 41, 245);

	public ColorF PopupFallbackBorder { get; set; } = new(60, 211, 255, 255);

	public ColorF ButtonFallbackFill { get; set; } = new(47, 61, 78, 255);

	UiElement IUiPopupOverlay.Host => this;

	protected override bool CapturesPointer => _buttonPressed;

	public void AddItem(string text, object? value = null, bool enabled = true)
		=> AddItem(new DropdownItem(text, value, enabled));

	public void AddItem(DropdownItem item)
	{
		_items.Add(item);
		if (_pendingSelectedIndex is { } pending && pending == _items.Count - 1)
		{
			_selectedIndex = pending;
			_pendingSelectedIndex = null;
		}
	}

	public void SetItems(IEnumerable<string> labels)
	{
		ArgumentNullException.ThrowIfNull(labels);
		var items = new List<DropdownItem>();
		foreach (var label in labels) items.Add(new DropdownItem(label, label));
		SetItems(items);
	}

	public void SetItems(IEnumerable<DropdownItem> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		_items.Clear();
		_items.AddRange(items);
		_popupScrollOffset = 0f;
		_hoveredIndex = -1;
		_pressedItemIndex = -1;

		if (_pendingSelectedIndex is { } pending)
		{
			_selectedIndex = pending >= 0 && pending < _items.Count ? pending : -1;
			_pendingSelectedIndex = null;
		}
		else if (_selectedIndex >= _items.Count)
		{
			_selectedIndex = -1;
		}

		if (_items.Count == 0 && _isOpen) Close();
	}

	public void ClearItems()
	{
		_items.Clear();
		_selectedIndex = -1;
		_pendingSelectedIndex = null;
		_popupScrollOffset = 0f;
		_hoveredIndex = -1;
		_pressedItemIndex = -1;
		if (_isOpen) Close();
	}

	public void SetSelectedIndexSilent(int index)
	{
		ValidateSelectedIndex(index);
		_pendingSelectedIndex = null;
		_selectedIndex = index;
	}

	internal void SetInitialSelectedIndex(int index)
	{
		if (index < -1)
			throw new ArgumentOutOfRangeException(nameof(index), index, "SelectedIndex must be -1 or non-negative.");

		if (_items.Count == 0 && index >= 0)
		{
			_pendingSelectedIndex = index;
			return;
		}

		SetSelectedIndexSilent(index < _items.Count ? index : -1);
	}

	public bool SelectByValue(object? value, bool silent = false)
	{
		for (var i = 0; i < _items.Count; i++)
		{
			if (!Equals(_items[i].Value, value)) continue;
			if (silent) SetSelectedIndexSilent(i);
			else SelectedIndex = i;
			return true;
		}

		return false;
	}

	public void Open()
	{
		if (_isOpen || !Enabled || !Visible || _items.Count == 0) return;

		_isOpen = true;
		_buttonPressed = false;
		_hoveredIndex = -1;
		_pressedItemIndex = -1;
		_draggingScrollbar = false;

		EnsureSelectedItemVisible();

		var root = FindRoot();
		if (root is not null)
		{
			root.OpenPopup(this);
			_lastPopupBounds = ComputeGeometry(root.Viewport).PopupRect;
		}
		else
		{
			_lastPopupBounds = ComputeGeometry(Vector2.Zero).PopupRect;
		}

		OpenStateChanged?.Invoke(this, true);
	}

	public void Close()
	{
		if (!_isOpen) return;

		FindRoot()?.ClosePopup(this);
		CloseOverlay();
	}

	public void Toggle()
	{
		if (_isOpen) Close();
		else Open();
	}

	void IUiPopupOverlay.CloseOverlay() => CloseOverlay();

	private void CloseOverlay()
	{
		if (!_isOpen) return;

		_isOpen = false;
		_buttonPressed = false;
		_draggingScrollbar = false;
		_hoveredIndex = -1;
		_pressedItemIndex = -1;
		_lastPopupBounds = RectangleF.Empty;
		OpenStateChanged?.Invoke(this, false);
	}

	protected override bool OnPointer(in PointerInput pointer)
	{
		if (!Enabled)
		{
			_buttonPressed = false;
			return false;
		}

		if (pointer.Pressed)
		{
			_buttonPressed = true;
			return true;
		}

		if (pointer.Released && _buttonPressed)
		{
			_buttonPressed = false;
			if (IsHovered) Toggle();
			return true;
		}

		return IsHovered || _buttonPressed;
	}

	protected override void OnDraw(ISpriteBatch batch)
	{
		DrawHeaderButton(batch);
		DrawHeaderContent(batch);
	}

	bool IUiPopupOverlay.HandleOverlayPointer(in PointerInput pointer, Vector2 viewport)
	{
		var geometry = ComputeGeometry(viewport);
		_lastPopupBounds = geometry.PopupRect;

		if (_draggingScrollbar)
		{
			if (pointer.Released || !pointer.IsDown)
			{
				_draggingScrollbar = false;
				return true;
			}

			ApplyScrollbarDrag(pointer.Position.Y, geometry);
			return true;
		}

		var insidePopup = geometry.PopupRect.Contains(pointer.Position.X, pointer.Position.Y);
		if (!insidePopup)
		{
			_hoveredIndex = -1;
			if (pointer.Released) _pressedItemIndex = -1;
			if (pointer.Pressed)
			{
				Close();
				return true;
			}

			return false;
		}

		if (pointer.Pressed && geometry.Scrollable &&
		    geometry.TrackRect.Contains(pointer.Position.X, pointer.Position.Y))
		{
			if (!geometry.KnobRect.Contains(pointer.Position.X, pointer.Position.Y))
			{
				var travel = MathF.Max(0f, geometry.TrackRect.Height - geometry.KnobRect.Height);
				if (travel > 0f && geometry.MaxScroll > 0f)
				{
					var targetKnobTop = Math.Clamp(
						pointer.Position.Y - geometry.KnobRect.Height / 2f - geometry.TrackRect.Y,
						0f,
						travel);
					_popupScrollOffset = targetKnobTop / travel * geometry.MaxScroll;
				}
			}

			_draggingScrollbar = true;
			_dragStartPointerY = pointer.Position.Y;
			_dragStartScrollOffset = _popupScrollOffset;
			return true;
		}

		var itemIndex = HitTestItem(pointer.Position, geometry.ItemViewport);
		_hoveredIndex = itemIndex >= 0 && _items[itemIndex].Enabled ? itemIndex : -1;

		if (pointer.Pressed)
		{
			_pressedItemIndex = itemIndex;
			return true;
		}

		if (pointer.Released)
		{
			var pressed = _pressedItemIndex;
			_pressedItemIndex = -1;
			if (itemIndex >= 0 && itemIndex < _items.Count && _items[itemIndex].Enabled &&
			    (pressed == -1 || pressed == itemIndex))
			{
				SelectedIndex = itemIndex;
				Close();
			}

		}

		return true;
	}

	bool IUiPopupOverlay.HandleOverlayScroll(in PointerInput pointer, Vector2 viewport)
	{
		var geometry = ComputeGeometry(viewport);
		_lastPopupBounds = geometry.PopupRect;

		if (!geometry.PopupRect.Contains(pointer.Position.X, pointer.Position.Y)) return false;
		if (geometry.MaxScroll <= 0f) return true;

		var next = Math.Clamp(_popupScrollOffset - pointer.ScrollDelta * ItemHeight, 0f, geometry.MaxScroll);
		_popupScrollOffset = next;
		return true;
	}

	void IUiPopupOverlay.DrawOverlay(ISpriteBatch batch, Vector2 viewport)
	{
		var geometry = ComputeGeometry(viewport);
		_lastPopupBounds = geometry.PopupRect;
		if (geometry.PopupRect.Width <= 0f || geometry.PopupRect.Height <= 0f) return;

		var baseLayer = (uint)Math.Max(0, PopupLayer);

		DrawPopupBackground(batch, geometry.PopupRect, baseLayer);

		if (geometry.ItemViewport is { Width: > 0f, Height: > 0f })
		{
			batch.PushClip(geometry.ItemViewport);
			try
			{
				DrawPopupItems(batch, geometry, baseLayer + 1);
			}
			finally
			{
				batch.PopClip();
			}
		}

		if (geometry.Scrollable)
		{
			DrawScrollbar(batch, geometry, baseLayer + 3);
		}
	}

	private void DrawHeaderButton(ISpriteBatch batch)
	{
		var texture = ResolveButtonTexture();
		var layer = (uint)Layer;

		if (texture is { IsNull: false, IsEmpty: false } path)
		{
			if (ButtonNineSlice is { } slice)
			{
				batch.DrawNineSlice(path, slice, Bounds, layer, ButtonTint);
				return;
			}

			batch.Draw(
				new RenderMetadata
				{
					Texture = path,
					Layer = layer,
					Color = ButtonTint,
					Size = Size,
				},
				Bounds.X,
				Bounds.Y);
			return;
		}

		batch.Draw(
			new RenderMetadata
			{
				Layer = layer,
				Color = ButtonFallbackFill,
				Size = Size,
			},
			Bounds.X,
			Bounds.Y);
	}

	private void DrawHeaderContent(ISpriteBatch batch)
	{
		var contentLayer = (uint)(Layer + 1);
		var rightPad = ArrowSize.X + 14f;
		var textRect = new RectangleF(
			Bounds.X + 12f,
			Bounds.Y,
			MathF.Max(0f, Bounds.Width - 12f - rightPad),
			Bounds.Height);

		var hasSelection = SelectedItem is not null;
		var displayText = hasSelection ? SelectedItem!.Value.Text : PlaceholderText;
		var textColor = !Enabled
			? DisabledTextColor
			: hasSelection
				? TextColor
				: PlaceholderColor;

		if (!string.IsNullOrEmpty(displayText) && textRect is { Width: > 0f, Height: > 0f })
		{
			batch.PushClip(textRect);
			try
			{
				DrawAlignedText(batch, displayText, textRect, contentLayer, textColor);
			}
			finally
			{
				batch.PopClip();
			}
		}

		var arrowTexture = _isOpen ? ArrowUpTexture : ArrowDownTexture;
		if (arrowTexture is { IsNull: false, IsEmpty: false } path && ArrowSize is { X: > 0f, Y: > 0f })
		{
			var arrowX = MathF.Round(Bounds.Right - 8f - ArrowSize.X);
			var arrowY = MathF.Round(Bounds.Y + (Bounds.Height - ArrowSize.Y) / 2f);
			batch.Draw(
				new RenderMetadata
				{
					Texture = path,
					Layer = contentLayer,
					Color = Enabled ? ButtonTint : DisabledTextColor,
					Size = ArrowSize,
				},
				arrowX,
				arrowY);
		}
	}

	private void DrawPopupBackground(ISpriteBatch batch, RectangleF popupRect, uint layer)
	{
		if (PopupBackgroundTexture is { IsNull: false, IsEmpty: false } path)
		{
			if (PopupBackgroundNineSlice is { } slice)
			{
				batch.DrawNineSlice(path, slice, popupRect, layer, PopupTint);
				return;
			}

			batch.Draw(
				new RenderMetadata
				{
					Texture = path,
					Layer = layer,
					Color = PopupTint,
					Size = new Vector2(popupRect.Width, popupRect.Height),
				},
				popupRect.X,
				popupRect.Y);
			return;
		}

		batch.Draw(
			new RenderMetadata
			{
				Layer = layer,
				Color = PopupFallbackFill,
				Size = new Vector2(popupRect.Width, popupRect.Height),
			},
			popupRect.X,
			popupRect.Y);

		DrawBorder(batch, popupRect, layer, PopupFallbackBorder, 1f);
	}

	private void DrawPopupItems(ISpriteBatch batch, in PopupGeometry geometry, uint highlightLayer)
	{
		var textLayer = highlightLayer + 1;
		var firstVisible = Math.Max(0, (int)MathF.Floor(_popupScrollOffset / ItemHeight));
		var lastVisible = Math.Min(_items.Count - 1,
			(int)MathF.Ceiling((_popupScrollOffset + geometry.ItemViewport.Height) / ItemHeight));

		for (var i = firstVisible; i <= lastVisible; i++)
		{
			var item = _items[i];
			var itemY = MathF.Round(geometry.ItemViewport.Y + i * ItemHeight - _popupScrollOffset);
			var itemRect = new RectangleF(geometry.ItemViewport.X, itemY, geometry.ItemViewport.Width, ItemHeight);

			if (i == _selectedIndex)
			{
				batch.Draw(
					new RenderMetadata
					{
						Layer = highlightLayer,
						Color = ItemSelectedColor,
						Size = new Vector2(itemRect.Width, itemRect.Height),
					},
					itemRect.X,
					itemRect.Y);
			}
			else if (i == _hoveredIndex && item.Enabled)
			{
				batch.Draw(
					new RenderMetadata
					{
						Layer = highlightLayer,
						Color = ItemHoverColor,
						Size = new Vector2(itemRect.Width, itemRect.Height),
					},
					itemRect.X,
					itemRect.Y);
			}

			var textRect = new RectangleF(itemRect.X + 8f, itemRect.Y, MathF.Max(0f, itemRect.Width - 16f), itemRect.Height);
			var color = !item.Enabled
				? DisabledTextColor
				: i == _selectedIndex
					? SelectedItemColor
					: TextColor;

			DrawAlignedText(batch, item.Text, textRect, textLayer, color);
		}
	}

	private void DrawScrollbar(ISpriteBatch batch, in PopupGeometry geometry, uint trackLayer)
	{
		if (ScrollTrackTexture is { IsNull: false, IsEmpty: false } trackPath)
		{
			if (ScrollTrackNineSlice is { } slice)
			{
				batch.DrawNineSlice(trackPath, slice, geometry.TrackRect, trackLayer, ScrollbarTint);
			}
			else
			{
				batch.Draw(
					new RenderMetadata
					{
						Texture = trackPath,
						Layer = trackLayer,
						Color = ScrollbarTint,
						Size = new Vector2(geometry.TrackRect.Width, geometry.TrackRect.Height),
					},
					geometry.TrackRect.X,
					geometry.TrackRect.Y);
			}
		}
		else
		{
			batch.Draw(
				new RenderMetadata
				{
					Layer = trackLayer,
					Color = new ColorF(16, 22, 30, 220),
					Size = new Vector2(geometry.TrackRect.Width, geometry.TrackRect.Height),
				},
				geometry.TrackRect.X,
				geometry.TrackRect.Y);
		}

		var knobLayer = trackLayer + 1;
		if (ScrollKnobTexture is { IsNull: false, IsEmpty: false } knobPath)
		{
			batch.Draw(
				new RenderMetadata
				{
					Texture = knobPath,
					Layer = knobLayer,
					Color = ScrollbarTint,
					Size = new Vector2(geometry.KnobRect.Width, geometry.KnobRect.Height),
				},
				geometry.KnobRect.X,
				geometry.KnobRect.Y);
		}
		else
		{
			batch.Draw(
				new RenderMetadata
				{
					Layer = knobLayer,
					Color = new ColorF(56, 76, 98, 255),
					Size = new Vector2(geometry.KnobRect.Width, geometry.KnobRect.Height),
				},
				geometry.KnobRect.X,
				geometry.KnobRect.Y);
		}
	}

	private void DrawAlignedText(ISpriteBatch batch, string text, RectangleF rect, uint layer, ColorF color)
	{
		if (string.IsNullOrEmpty(text)) return;

		var size = batch.MeasureText(text, TextSize);
		var offset = batch.MeasureTextOffset(text, TextSize);
		var x = TextAlignment switch
		{
			TextAlignment.Center => rect.X + (rect.Width - size.X) / 2f - offset.X,
			TextAlignment.Right => rect.Right - size.X - offset.X,
			_ => rect.X - offset.X,
		};
		var y = rect.Y + (rect.Height - size.Y) / 2f - offset.Y;

		batch.DrawText(text, TextSize, MathF.Round(x), MathF.Round(y), layer, color, TextOutline);
	}

	private static void DrawBorder(ISpriteBatch batch, RectangleF rect, uint layer, ColorF color, float thickness)
	{
		batch.Draw(new RenderMetadata { Layer = layer, Color = color, Size = new Vector2(rect.Width, thickness) },
			rect.X, rect.Y);
		batch.Draw(new RenderMetadata { Layer = layer, Color = color, Size = new Vector2(rect.Width, thickness) },
			rect.X, rect.Bottom - thickness);
		batch.Draw(new RenderMetadata { Layer = layer, Color = color, Size = new Vector2(thickness, rect.Height) },
			rect.X, rect.Y);
		batch.Draw(new RenderMetadata { Layer = layer, Color = color, Size = new Vector2(thickness, rect.Height) },
			rect.Right - thickness, rect.Y);
	}

	private UPath? ResolveButtonTexture()
	{
		var preferred = !Enabled
			? DisableTexture
			: _buttonPressed || _isOpen
				? PressedTexture
				: IsHovered
					? HoverTexture
					: NormalTexture;

		if (preferred is { IsNull: false, IsEmpty: false }) return preferred;
		if (NormalTexture is { IsNull: false, IsEmpty: false }) return NormalTexture;
		return null;
	}

	private void ApplyScrollbarDrag(float pointerY, in PopupGeometry geometry)
	{
		var travel = MathF.Max(0f, geometry.TrackRect.Height - geometry.KnobRect.Height);
		if (travel <= 0f || geometry.MaxScroll <= 0f) return;

		var deltaY = pointerY - _dragStartPointerY;
		_popupScrollOffset = Math.Clamp(_dragStartScrollOffset + deltaY / travel * geometry.MaxScroll, 0f, geometry.MaxScroll);
	}

	private int HitTestItem(Vector2 point, RectangleF itemViewport)
	{
		if (!itemViewport.Contains(point.X, point.Y)) return -1;

		var index = (int)MathF.Floor((point.Y - itemViewport.Y + _popupScrollOffset) / ItemHeight);
		return index >= 0 && index < _items.Count ? index : -1;
	}

	private void EnsureSelectedItemVisible()
	{
		var maxVisible = Math.Max(1, MaxVisibleItems);
		var contentAreaHeight = Math.Min(_items.Count, maxVisible) * ItemHeight;
		var maxScroll = MathF.Max(0f, _items.Count * ItemHeight - contentAreaHeight);
		_popupScrollOffset = Math.Clamp(_popupScrollOffset, 0f, maxScroll);

		if (_selectedIndex < 0 || _selectedIndex >= _items.Count || maxScroll <= 0f) return;

		var itemTop = _selectedIndex * ItemHeight;
		var itemBottom = itemTop + ItemHeight;
		if (itemTop < _popupScrollOffset)
			_popupScrollOffset = itemTop;
		else if (itemBottom > _popupScrollOffset + contentAreaHeight)
			_popupScrollOffset = itemBottom - contentAreaHeight;

		_popupScrollOffset = Math.Clamp(_popupScrollOffset, 0f, maxScroll);
	}

	private PopupGeometry ComputeGeometry(Vector2 viewport)
	{
		var maxVisible = Math.Max(1, MaxVisibleItems);
		var visibleCount = Math.Min(_items.Count, maxVisible);
		var totalContentHeight = _items.Count * ItemHeight;
		var contentAreaHeight = visibleCount * ItemHeight;
		var popupHeight = MathF.Round(contentAreaHeight + PopupPadding * 2f);
		var popupWidth = MathF.Round(MathF.Max(Bounds.Width, 32f));

		var x = MathF.Round(Bounds.X);
		var y = MathF.Round(Bounds.Bottom + PopupSpacing);

		if (viewport.Y > 0f && y + popupHeight > viewport.Y && Bounds.Y - PopupSpacing - popupHeight >= 0f)
		{
			y = MathF.Round(Bounds.Y - PopupSpacing - popupHeight);
		}

		if (viewport.X > 0f)
			x = MathF.Round(Math.Clamp(x, 0f, MathF.Max(0f, viewport.X - popupWidth)));
		if (viewport.Y > 0f)
			y = MathF.Round(Math.Clamp(y, 0f, MathF.Max(0f, viewport.Y - popupHeight)));

		var popupRect = new RectangleF(x, y, popupWidth, popupHeight);
		var maxScroll = MathF.Max(0f, totalContentHeight - contentAreaHeight);
		var scrollable = maxScroll > 0f;
		var clampedScroll = Math.Clamp(_popupScrollOffset, 0f, maxScroll);
		_popupScrollOffset = clampedScroll;

		var trackReserve = scrollable ? ScrollbarWidth + ScrollbarSpacing : 0f;
		var itemViewport = new RectangleF(
			popupRect.X + PopupPadding,
			popupRect.Y + PopupPadding,
			MathF.Max(0f, popupRect.Width - PopupPadding * 2f - trackReserve),
			contentAreaHeight);

		RectangleF trackRect = RectangleF.Empty;
		RectangleF knobRect = RectangleF.Empty;
		if (scrollable && ScrollbarWidth > 0f && contentAreaHeight > 0f)
		{
			var trackX = MathF.Round(popupRect.Right - PopupPadding - ScrollbarWidth);
			var trackY = MathF.Round(itemViewport.Y);
			var trackHeight = MathF.Round(itemViewport.Height);
			trackRect = new RectangleF(trackX, trackY, ScrollbarWidth, trackHeight);

			var knobHeight = MathF.Min(ScrollbarKnobHeight, trackHeight);
			var travel = MathF.Max(0f, trackHeight - knobHeight);
			var progress = maxScroll > 0f ? clampedScroll / maxScroll : 0f;
			var knobY = MathF.Round(trackY + travel * progress);
			knobRect = new RectangleF(trackX, knobY, ScrollbarWidth, knobHeight);
		}

		return new PopupGeometry(popupRect, itemViewport, trackRect, knobRect, maxScroll, scrollable);
	}

	private void ValidateSelectedIndex(int index)
	{
		if (index < -1 || index >= _items.Count)
			throw new ArgumentOutOfRangeException(nameof(index), index,
				$"SelectedIndex must be between -1 and {_items.Count - 1}.");
	}

	private readonly record struct PopupGeometry(
		RectangleF PopupRect,
		RectangleF ItemViewport,
		RectangleF TrackRect,
		RectangleF KnobRect,
		float MaxScroll,
		bool Scrollable);
}
