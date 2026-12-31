using System;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using EdgeOfPlain.Core.Mods.Loading;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.Views;

/// <summary>
/// Shown when the editor cannot load its mods. The only action is OK, after which the application exits.
/// </summary>
public partial class ModLoadErrorDialog : Window
{
    public ModLoadErrorDialog()
        : this(new InvalidOperationException("Mod loading failed."))
    {
    }

    public ModLoadErrorDialog(Exception error, double uiScale = 1, string modDirectory = "")
    {
        InitializeComponent();

        Title = LocalizationService.Get("Dialog.ModLoadTitle");
        HeadingText.Text = LocalizationService.Get("Dialog.ModLoadHeading");
        MessageText.Text = LocalizationService.Format("Dialog.ModLoadMessage", modDirectory);
        DetailsText.Text = FormatDetails(error);

        var scale = UiScaleService.Clamp(uiScale);
        Width = Math.Round(580 * scale);
        if (Math.Abs(scale - 1) > 0.0001)
        {
            ScaleHost.LayoutTransform = new ScaleTransform(scale, scale);
        }

        OkButton.Click += (_, _) => Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }

        base.OnKeyDown(e);
    }

    public static string FormatDetails(Exception error)
    {
        var builder = new StringBuilder();

        if (error is ModLoadException loadError)
        {
            builder.Append("Mod: ").AppendLine(string.IsNullOrEmpty(loadError.ModId) ? "(unknown)" : loadError.ModId);
            builder.Append("Phase: ").AppendLine(loadError.Phase.ToString());
            if (!string.IsNullOrEmpty(loadError.PackagePath))
            {
                builder.Append("Package: ").AppendLine(loadError.PackagePath);
            }
        }

        for (var current = error; current is not null; current = current.InnerException)
        {
            if (current != error)
            {
                builder.Append(" ---> ");
            }

            builder.Append(current.GetType().Name).Append(": ").AppendLine(current.Message);
        }

        return builder.ToString().TrimEnd();
    }
}
