using System;
using Avalonia;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Scales fonts and metrics for popup surfaces (dropdown menus, context menus, combo popups, and
/// tooltips) that live in separate top-level windows outside <c>LayoutTransformControl</c>.
/// </summary>
public static class UiScaleService
{
    public const double MinScale = 0.8;
    public const double MaxScale = 1.5;

    private const double BaseMenuFontSize = 12.5;
    private const double BaseMenuGestureFontSize = 11.0;
    private const double BaseMenuMinHeight = 28.0;
    private const double BaseMenuHorizontalPadding = 10.0;
    private const double BaseMenuVerticalPadding = 5.0;
    private const double BaseComboFontSize = 12.0;
    private const double BaseToolTipFontSize = 11.5;

    public static double CurrentScale { get; private set; } = 1;

    public static double Clamp(double value)
        => double.IsFinite(value) ? Math.Clamp(value, MinScale, MaxScale) : 1;

    public static double ScaledFontSize(double baseSize, double scale)
        => Math.Round(baseSize * Clamp(scale), 2);

    public static void Apply(double scale)
    {
        var clamped = Clamp(scale);
        CurrentScale = clamped;

        if (Application.Current is not { } app)
        {
            return;
        }

        app.Resources["MenuPopupFontSize"] = ScaledFontSize(BaseMenuFontSize, clamped);
        app.Resources["MenuPopupGestureFontSize"] = ScaledFontSize(BaseMenuGestureFontSize, clamped);
        app.Resources["MenuPopupMinHeight"] = Math.Round(BaseMenuMinHeight * clamped, 1);
        app.Resources["MenuPopupPadding"] = new Thickness(
            Math.Round(BaseMenuHorizontalPadding * clamped, 1),
            Math.Round(BaseMenuVerticalPadding * clamped, 1));
        app.Resources["ComboPopupFontSize"] = ScaledFontSize(BaseComboFontSize, clamped);
        app.Resources["ToolTipFontSize"] = ScaledFontSize(BaseToolTipFontSize, clamped);
    }
}
