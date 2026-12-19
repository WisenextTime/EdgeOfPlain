using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.UI.Widgets.Buttons;

public sealed class TextureButton() : UiButtonBase
{
	public TextureButton(UiTheme theme) : this()
	{
		NormalTexture = theme.ResolvePath(theme.ButtonNormal);
		HoverTexture = theme.ResolvePath(theme.ButtonHover);
		PressedTexture = theme.ResolvePath(theme.ButtonPressed);
		DisableTexture = theme.ResolvePath(theme.ButtonDisable);
		Background = theme.ButtonNineSlice;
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

	public override bool TrySetXmlAttribute(string name, string value, in UiXmlContext context)
	{
		if (base.TrySetXmlAttribute(name, value, in context)) return true;

		if (name.Equals("nineslice", System.StringComparison.OrdinalIgnoreCase))
		{
			Background = UiXmlParsers.ParseNineSlice(value, name);
			return true;
		}

		return false;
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