using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public sealed class Panel() : UiElement
{
	public Panel(UiTheme theme) : this()
	{
		if (theme.TryGetSprite(UiThemeKeys.Textures.Panel, UiThemeKeys.NineSlices.Panel, out var texture, out var slice))
		{
			BackgroundTexture = texture;
			BackgroundNineSlice = slice;
		}
	}

	public Panel(UPath texture, NineSlice? nineSlice = null, ColorF? tint = null) : this()
	{
		Texture = texture;
		NineSlice = nineSlice;

		if (tint is { } color) Tint = color;
	}

	public UPath Texture
	{
		get => BackgroundTexture;
		set => BackgroundTexture = value;
	}

	public NineSlice? NineSlice
	{
		get => BackgroundNineSlice;
		set => BackgroundNineSlice = value;
	}

	public ColorF Tint
	{
		get => BackgroundTint;
		set => BackgroundTint = value;
	}
}
