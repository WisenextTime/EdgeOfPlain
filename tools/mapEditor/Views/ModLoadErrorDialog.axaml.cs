using System;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using EdgeOfPlain.Core.Framework.Mods.Loading;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.Views;

/// <summary>
/// Shown when the editor cannot load its mods. The only action is OK, after which the application exits.
/// </summary>
public partial class ModLoadErrorDialog : Window
{
    public ModLoadErrorDialog()
        : this(new InvalidOperationException("Mod loading failed."), 1)
    {
    }

    public ModLoadErrorDialog(Exception error, double uiScale = 1)
    {
        InitializeComponent();

        Title = LocalizationService.Get("Dialog.ModLoadTitle");
        HeadingText.Text = LocalizationService.Get("Dialog.ModLoadHeading");
        MessageText.Text = LocalizationService.Format("Dialog.ModLoadMessage", EditorBootstrap.ModDirectory);
        DetailsText.Text = FormatDetails(error);

        if (uiScale > 0 && Math.Abs(uiScale - 1) > 0.0001)
        {
            ScaleHost.LayoutTransform = new ScaleTransform(uiScale, uiScale);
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
