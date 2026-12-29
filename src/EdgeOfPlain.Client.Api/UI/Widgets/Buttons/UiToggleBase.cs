using System;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets.Buttons;

public abstract class UiToggleBase : UiElement
{
	private bool _isChecked;
	private bool _isPressed;

	protected UiToggleBase()
	{
		PointerBlockMode = PointerBlockMode.Consume;
	}

	public bool IsChecked
	{
		get => _isChecked;
		set
		{
			if (_isChecked == value) return;
			_isChecked = value;
			CheckedChanged?.Invoke(this, _isChecked);
		}
	}

	public void SetCheckedSilent(bool value) => _isChecked = value;

	public event Action<UiToggleBase, bool>? CheckedChanged;

	public bool IsPressed => _isPressed;

	public UPath UncheckedNormalTexture { get; set; }

	public UPath UncheckedHoverTexture { get; set; }

	public UPath UncheckedDisabledTexture { get; set; }

	public UPath CheckedNormalTexture { get; set; }

	public UPath CheckedHoverTexture { get; set; }

	public UPath CheckedDisabledTexture { get; set; }

	public ColorF Tint { get; set; } = ColorF.White;

	protected override bool CapturesPointer => _isPressed;

	protected override bool OnPointer(in PointerInput pointer)
	{
		if (!Enabled)
		{
			_isPressed = false;
			return false;
		}

		if (pointer.Pressed)
		{
			_isPressed = true;
			return true;
		}

		if (pointer.Released && _isPressed)
		{
			_isPressed = false;
			if (IsHovered) IsChecked = !IsChecked;
			return true;
		}

		return IsHovered || _isPressed;
	}

	protected override void OnDraw(ISpriteBatch batch)
	{
		var texture = ResolveTexture();
		if (texture is not { IsNull: false, IsEmpty: false } path) return;

		batch.Draw(
			new RenderMetadata
			{
				Texture = path,
				Layer = (uint)Layer,
				Color = Tint,
				Size = Size,
			},
			Bounds.X,
			Bounds.Y);
	}

	private UPath? ResolveTexture()
	{
		var preferred = (_isChecked, Enabled, IsHovered) switch
		{
			(true, false, _) => CheckedDisabledTexture,
			(true, true, true) => CheckedHoverTexture,
			(true, true, false) => CheckedNormalTexture,
			(false, false, _) => UncheckedDisabledTexture,
			(false, true, true) => UncheckedHoverTexture,
			(false, true, false) => UncheckedNormalTexture,
		};

		if (preferred is { IsNull: false, IsEmpty: false }) return preferred;

		var primary = _isChecked ? CheckedNormalTexture : UncheckedNormalTexture;
		if (primary is { IsNull: false, IsEmpty: false }) return primary;

		if (UncheckedNormalTexture is { IsNull: false, IsEmpty: false }) return UncheckedNormalTexture;
		return null;
	}
}
