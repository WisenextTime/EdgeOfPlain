using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets.Buttons;

public sealed class TextureButton() : UiButtonBase
{
	public TextureButton(UiTheme theme) : this()
	{
		NormalTexture = theme.GetTexture(UiThemeKeys.Textures.ButtonNormal);
		HoverTexture = theme.GetTexture(UiThemeKeys.Textures.ButtonHover);
		PressedTexture = theme.GetTexture(UiThemeKeys.Textures.ButtonPressed);
		DisableTexture = theme.GetTexture(UiThemeKeys.Textures.ButtonDisable);
		Background = theme.GetNineSlice(UiThemeKeys.NineSlices.Button);
	}
	public UPath NormalTexture { get; set; }

	public UPath HoverTexture { get; set; }

	public UPath PressedTexture { get; set; }
	public UPath DisableTexture { get; set; }
	public NineSlice? Background { get; set; }

	public ColorF Tint { get; set; } = ColorF.White;

	protected override void DrawButton(ISpriteBatch batch)
	{
		var texture = ResolveTexture();

		if (texture is not { IsEmpty: false } path) return;

		if (Background is { } slice)
		{
			batch.DrawNineSlice(path, slice, Bounds, (uint)Layer, Tint);

			return;
		}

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
		var resolved = Enabled switch
		{
			false => DisableTexture,
			_ => IsPressed
				? PressedTexture
				: IsHovered
					? HoverTexture
					: NormalTexture,
		};

		return resolved is { IsNull: false, IsEmpty: false } ? resolved : NormalTexture;
	}
}