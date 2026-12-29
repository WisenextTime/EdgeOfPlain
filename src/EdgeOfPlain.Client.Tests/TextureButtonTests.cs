using System.Numerics;
using System.Reflection;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using Xunit;
using Zio;

namespace EdgeOfPlain.Client.Tests;

public sealed class TextureButtonTests
{
	[Fact]
	public void HoverAndPressedResolveTextures()
	{
		var button = new TextureButton
		{
			NormalTexture = "/normal",
			HoverTexture = "/hover",
			PressedTexture = "/pressed",
			DisableTexture = "/disabled",
		};
		button.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(160f, 70f));

		var root = new UiRoot();
		root.Add(button);
		root.Resize(new Vector2(1280f, 720f));

		Assert.False(button.IsHovered);

		root.UpdatePointer(new PointerInput(new Vector2(100f, 75f), false, false, false));
		Assert.True(button.IsHovered);
		Assert.Equal("/hover", Resolve(button)?.FullName);

		root.UpdatePointer(new PointerInput(new Vector2(100f, 75f), true, true, false));
		Assert.True(button.IsPressed);
		Assert.Equal("/pressed", Resolve(button)?.FullName);

		root.UpdatePointer(new PointerInput(new Vector2(100f, 75f), false, false, true));
		Assert.False(button.IsPressed);
		Assert.Equal("/hover", Resolve(button)?.FullName);
	}

	private static UPath? Resolve(TextureButton button)
		=> (UPath?)typeof(TextureButton)
			.GetMethod("ResolveTexture", BindingFlags.NonPublic | BindingFlags.Instance)!
			.Invoke(button, null);
}
