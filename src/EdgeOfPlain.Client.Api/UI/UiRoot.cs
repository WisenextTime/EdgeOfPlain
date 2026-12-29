using System;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;

namespace EdgeOfPlain.Client.Api.UI;

public sealed class UiRoot : UiElement
{
	private IUiPopupOverlay? _activePopup;

	public UiRoot()
	{
		AnchorMin = Vector2.Zero;
		AnchorMax = Vector2.One;
	}

	public Vector2 Viewport => Size;

	public bool PointerOverUi { get; private set; }

	public PointerResult LastPointerResult { get; private set; }

	public UiTooltip TooltipOverlay { get; } = new();

	public IconCatalog? Icons
	{
		get => TooltipOverlay.Icons;
		set => TooltipOverlay.Icons = value;
	}

	internal void OpenPopup(IUiPopupOverlay popup)
	{
		if (ReferenceEquals(_activePopup, popup)) return;

		_activePopup?.CloseOverlay();
		_activePopup = popup;
	}

	internal void ClosePopup(IUiPopupOverlay popup)
	{
		if (ReferenceEquals(_activePopup, popup))
			_activePopup = null;
	}

	public void Resize(Vector2 viewport)
	{
		if (viewport.X <= 0f || viewport.Y <= 0f) return;

		Layout(viewport);
	}

	public bool Update(IInputState input)
	{
		ArgumentNullException.ThrowIfNull(input);

		return UpdatePointer(new PointerInput(
			input.MousePosition,
			input.IsMouseButtonDown(MouseButton.Left),
			input.WasMouseButtonPressed(MouseButton.Left),
			input.WasMouseButtonReleased(MouseButton.Left),
			input.ScrollDelta));
	}

	public bool UpdatePointer(in PointerInput pointer)
	{
		ValidateActivePopup();

		if (_activePopup is { IsOpen: true } popup)
		{
			if (pointer.ScrollDelta != 0f && popup.HandleOverlayScroll(pointer, Viewport))
			{
				LastPointerResult = PointerResult.Handled;
				PointerOverUi = true;
				TooltipOverlay.UpdatePointer(this, pointer);
				return true;
			}

			if (popup.HandleOverlayPointer(pointer, Viewport))
			{
				ClearHover();
				LastPointerResult = PointerResult.Handled;
				PointerOverUi = true;
				TooltipOverlay.UpdatePointer(this, pointer);
				return true;
			}
		}

		LastPointerResult = DispatchPointer(pointer);
		if (pointer.ScrollDelta != 0f && DispatchScroll(pointer) && LastPointerResult == PointerResult.Pass)
			LastPointerResult = PointerResult.Handled;
		PointerOverUi = LastPointerResult != PointerResult.Pass;
		TooltipOverlay.UpdatePointer(this, pointer);

		return PointerOverUi;
	}

	public void UpdateTooltip(float deltaSeconds) => TooltipOverlay.Advance(this, deltaSeconds);

	public void ResetTooltip() => TooltipOverlay.Reset();

	protected override void OnCleared()
	{
		var popup = _activePopup;
		_activePopup = null;
		popup?.CloseOverlay();
		TooltipOverlay.Reset();
	}

	protected override void OnAfterDraw(ISpriteBatch batch)
	{
		ValidateActivePopup();
		_activePopup?.DrawOverlay(batch, Viewport);
		TooltipOverlay.Draw(this, batch, Viewport);
	}

	private void ValidateActivePopup()
	{
		if (_activePopup is null) return;
		if (_activePopup.IsOpen && IsHostActive(_activePopup.Host)) return;

		var popup = _activePopup;
		_activePopup = null;
		popup.CloseOverlay();
	}

	private bool IsHostActive(UiElement host)
	{
		UiElement? current = host;
		while (current is not null)
		{
			if (!current.Visible || !current.Enabled) return false;
			if (ReferenceEquals(current, this)) return true;
			current = current.Parent;
		}

		return false;
	}
}