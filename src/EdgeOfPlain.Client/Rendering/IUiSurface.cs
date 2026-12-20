using System.Numerics;
using SFML.Graphics;
using SFML.System;

namespace EdgeOfPlain.Client.Rendering;

public interface IUiSurface : IRenderTarget
{
	Vector2 SizeF { get; }

	float Scale { get; }

	Vector2 Offset { get; }

	bool Sync(Vector2u windowSize);

	Vector2 WindowToUi(Vector2 window);

	Vector2 UiToWindow(Vector2 ui);

	void ClearTransparent();

	void Compose(IRenderTarget window);
}
