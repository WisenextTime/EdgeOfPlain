using System.Numerics;

namespace EdgeOfPlain.Client.UI.Widgets.Buttons;

public sealed class Switch : UiToggleBase
{
	public static readonly Vector2 DefaultSize = new(38f, 24f);

	public Switch()
	{
		SetSize(DefaultSize);
	}

	public Switch(UiTheme theme) : this()
	{
		UncheckedNormalTexture = theme.ResolvePath(theme.Switch);
		UncheckedHoverTexture = theme.ResolvePath(theme.SwitchHover);
		UncheckedDisabledTexture = theme.ResolvePath(theme.SwitchDisabled);
		CheckedNormalTexture = theme.ResolvePath(theme.SwitchPressed);
		CheckedHoverTexture = theme.ResolvePath(theme.SwitchPressedHover);
		CheckedDisabledTexture = theme.ResolvePath(theme.SwitchPressedDisable);
	}
}
