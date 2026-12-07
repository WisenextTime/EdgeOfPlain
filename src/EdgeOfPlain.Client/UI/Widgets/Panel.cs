using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.UI.Widgets;

public sealed class Panel() : UiElement
{
	public Panel(UiTheme theme) : this()
	{
		var texture = theme.ResolvePath(theme.Panel);
		BackgroundTexture = texture;

		if (texture is { IsNull: false, IsEmpty: false }) BackgroundNineSlice = theme.PanelNineSlice;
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
