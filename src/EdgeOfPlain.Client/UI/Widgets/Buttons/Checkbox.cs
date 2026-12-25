using System.Numerics;

namespace EdgeOfPlain.Client.UI.Widgets.Buttons;

public sealed class Checkbox : UiToggleBase
{
	public static readonly Vector2 DefaultSize = new(24f, 24f);

	public Checkbox()
	{
		SetSize(DefaultSize);
	}

	public Checkbox(UiTheme theme) : this()
	{
		UncheckedNormalTexture = theme.ResolvePath(theme.Checkbox);
		UncheckedHoverTexture = theme.ResolvePath(theme.CheckboxHover);
		UncheckedDisabledTexture = theme.ResolvePath(theme.CheckboxDisabled);
		CheckedNormalTexture = theme.ResolvePath(theme.CheckboxPressed);
		CheckedHoverTexture = theme.ResolvePath(theme.CheckboxPressedHover);
		CheckedDisabledTexture = theme.ResolvePath(theme.CheckboxPressedDisable);
	}
}
