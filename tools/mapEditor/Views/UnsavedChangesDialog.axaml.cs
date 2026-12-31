using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.Views;

public partial class UnsavedChangesDialog : Window
{
    public UnsavedChangesDialog()
        : this(string.Empty)
    {
    }

    public UnsavedChangesDialog(string documentName, double uiScale = 1)
    {
        InitializeComponent();

        Title = LocalizationService.Get("Dialog.UnsavedTitle");
        HeadingText.Text = LocalizationService.Format("Dialog.UnsavedHeading", documentName);
        MessageText.Text = LocalizationService.Get("Dialog.UnsavedMessage");

        // The dialog lives outside the main window's LayoutTransformControl, so it scales itself.
        var scale = UiScaleService.Clamp(uiScale);
        Width = Math.Round(460 * scale);
        if (Math.Abs(scale - 1) > 0.0001)
        {
            ScaleHost.LayoutTransform = new ScaleTransform(scale, scale);
        }

        SaveButton.Click += (_, _) => Complete(UnsavedChangesChoice.Save);
        DiscardButton.Click += (_, _) => Complete(UnsavedChangesChoice.Discard);
        CancelButton.Click += (_, _) => Complete(UnsavedChangesChoice.Cancel);
    }

    /// <summary>The button the user pressed; null when the window was closed another way.</summary>
    public UnsavedChangesChoice? Choice { get; private set; }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Complete(UnsavedChangesChoice.Cancel);
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Complete(UnsavedChangesChoice.Save);
            return;
        }

        base.OnKeyDown(e);
    }

    private void Complete(UnsavedChangesChoice choice)
    {
        Choice = choice;
        Close();
    }
}
