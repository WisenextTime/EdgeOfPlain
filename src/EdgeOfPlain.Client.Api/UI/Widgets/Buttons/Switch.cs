using System.Numerics;

namespace EdgeOfPlain.Client.Api.UI.Widgets.Buttons;

public sealed class Switch : UiToggleBase
{
	public static readonly Vector2 DefaultSize = new(38f, 24f);

	public Switch()
	{
		SetSize(DefaultSize);
	}

	public Switch(UiTheme theme) : this()
	{
		UncheckedNormalTexture = theme.GetTexture(UiThemeKeys.Textures.Switch);
		UncheckedHoverTexture = theme.GetTexture(UiThemeKeys.Textures.SwitchHover);
		UncheckedDisabledTexture = theme.GetTexture(UiThemeKeys.Textures.SwitchDisabled);
		CheckedNormalTexture = theme.GetTexture(UiThemeKeys.Textures.SwitchPressed);
		CheckedHoverTexture = theme.GetTexture(UiThemeKeys.Textures.SwitchPressedHover);
		CheckedDisabledTexture = theme.GetTexture(UiThemeKeys.Textures.SwitchPressedDisable);
	}
}
