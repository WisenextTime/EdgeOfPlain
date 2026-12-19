using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.UI;

public class UiTheme
{
	public static UiTheme Default => _themes["default"];
	public static IReadOnlyDictionary<string, UiTheme> Themes => _themes.AsReadOnly();
	public static void AddTheme(string name, UiTheme theme) => _themes[name] = theme;
	public static bool TryGetTheme(string name, [NotNullWhen(true)] out UiTheme? theme) => _themes.TryGetValue(name, out theme);
	public static bool TryGetDefault([NotNullWhen(true)] out UiTheme? theme) => _themes.TryGetValue("default", out theme);
	internal static void ClearThemes() => _themes.Clear();
	private static readonly Dictionary<string, UiTheme> _themes = new(StringComparer.OrdinalIgnoreCase);

	public string BasePath { get; set; } = "/";
	public UPath ResolvePath(string path)
		=> string.IsNullOrWhiteSpace(path) ? UPath.Empty : path.StartsWith('/') ? path : BasePath + path;

	public string ButtonNormal { get; set; } = string.Empty;
	public string ButtonHover { get; set; } = string.Empty;
	public string ButtonPressed { get; set; } = string.Empty;
	public string ButtonDisable { get; set; } = string.Empty;
	public NineSlice ButtonNineSlice { get; set; }
	
	public string ColoredButtonBackground { get; set; } = string.Empty;
	public NineSlice ColoredButtonNineSlice { get; set; }
	public ColorF ColoredButtonNormalColor { get; set; } = ColorF.White;
	public ColorF ColoredButtonHoverColor { get; set; } = ColorF.White;
	public ColorF ColoredButtonPressedColor { get; set; } = ColorF.White;
	public ColorF ColoredButtonDisableColor { get; set; } = ColorF.White;
	public ColorF ColoredButtonBorderColor { get; set; } = ColorF.White;
	public ColorF ColoredButtonDisableBorderColor { get; set; } = ColorF.White;

	public string Panel { get; set; } = string.Empty;
	public string PanelBox { get; set; } = string.Empty;
	public NineSlice PanelNineSlice { get; set; }
	public string InputBox { get; set; } = string.Empty;
	public string InputBoxFocus { get; set; } = string.Empty;
	public NineSlice InputBoxNineSlice { get; set; }

	public string Tooltip { get; set; } = string.Empty;
	public NineSlice TooltipNineSlice { get; set; }

	public string Checkbox { get; set; } = string.Empty;
	public string CheckboxHover { get; set; } = string.Empty;
	public string CheckboxPressed { get; set; } = string.Empty;
	public string CheckboxDisabled { get; set; } = string.Empty;
	public string CheckboxPressedHover { get; set; } = string.Empty;
	public string CheckboxPressedDisable { get; set; } = string.Empty;

	public string Radio { get; set; } = string.Empty;
	public string RadioHover { get; set; } = string.Empty;
	public string RadioPressed { get; set; } = string.Empty;
	public string RadioDisabled { get; set; } = string.Empty;
	public string RadioPressedHover { get; set; } = string.Empty;
	public string RadioPressedDisable { get; set; } = string.Empty;

	public string Switch { get; set; } = string.Empty;
	public string SwitchHover { get; set; } = string.Empty;
	public string SwitchPressed { get; set; } = string.Empty;
	public string SwitchDisabled { get; set; } = string.Empty;
	public string SwitchPressedHover { get; set; } = string.Empty;
	public string SwitchPressedDisable { get; set; } = string.Empty;

	public string ScrollBackground { get; set; } = string.Empty;
	public NineSlice ScrollBoxNineSlice { get; set; }
	public string ScrollKnob { get; set; } = string.Empty;
	public NineSlice ScrollKnobNineSlice { get; set; }
	public string SliderBackground { get; set; } = string.Empty;
	public NineSlice SliderNineSlice { get; set; }
	public string SliderKnob { get; set; } = string.Empty;
	public NineSlice SliderKnobNineSlice { get; set; }
	public string ProgressBackground { get; set; } = string.Empty;
	public NineSlice ProgressNineSlice { get; set; }
	public string ProgressFill { get; set; } = string.Empty;
	public NineSlice ProgressFillNineSlice { get; set; }

	public string Selection { get; set; } = string.Empty;
	public NineSlice SelectionNineSlice { get; set; }

	public string ArrowUp { get; set; } = string.Empty;
	public string ArrowDown { get; set; } = string.Empty;
	public string ArrowLeft { get; set; } = string.Empty;
	public string ArrowRight { get; set; } = string.Empty;
}