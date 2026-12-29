using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Api.UI;

internal interface IUiPopupOverlay
{
	UiElement Host { get; }
	bool IsOpen { get; }
	bool HandleOverlayPointer(in PointerInput pointer, Vector2 viewport);
	bool HandleOverlayScroll(in PointerInput pointer, Vector2 viewport);
	void DrawOverlay(ISpriteBatch batch, Vector2 viewport);
	void CloseOverlay();
}
