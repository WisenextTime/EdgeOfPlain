using System.Numerics;

namespace EdgeOfPlain.Client.Api.UI.Widgets.Buttons;

public sealed class Checkbox : UiToggleBase
{
	public static readonly Vector2 DefaultSize = new(24f, 24f);

	public Checkbox()
	{
		SetSize(DefaultSize);
	}

	public Checkbox(UiTheme theme) : this()
	{
		UncheckedNormalTexture = theme.GetTexture(UiThemeKeys.Textures.Checkbox);
		UncheckedHoverTexture = theme.GetTexture(UiThemeKeys.Textures.CheckboxHover);
		UncheckedDisabledTexture = theme.GetTexture(UiThemeKeys.Textures.CheckboxDisabled);
		CheckedNormalTexture = theme.GetTexture(UiThemeKeys.Textures.CheckboxPressed);
		CheckedHoverTexture = theme.GetTexture(UiThemeKeys.Textures.CheckboxPressedHover);
		CheckedDisabledTexture = theme.GetTexture(UiThemeKeys.Textures.CheckboxPressedDisable);
	}
}
