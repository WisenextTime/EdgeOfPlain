using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.Views;

public partial class MapSizeDialog : Window
{
    public const double BaseWidth = 380;

    public MapSizeDialog()
        : this(string.Empty, 32, 32)
    {
    }

    public MapSizeDialog(string title, int width, int height, double uiScale = 1)
    {
        InitializeComponent();

        var scale = UiScaleService.Clamp(uiScale);
        Title = title;
        WidthInput.Value = Math.Clamp(width, 1, 512);
        HeightInput.Value = Math.Clamp(height, 1, 512);

        Width = Math.Round(BaseWidth * scale);
        if (Math.Abs(scale - 1) > 0.0001)
        {
            ScaleHost.LayoutTransform = new ScaleTransform(scale, scale);
        }

        Preset32Button.Click += (_, _) => ApplyPreset(32);
        Preset64Button.Click += (_, _) => ApplyPreset(64);
        Preset128Button.Click += (_, _) => ApplyPreset(128);
        Preset256Button.Click += (_, _) => ApplyPreset(256);

        OkButton.Click += (_, _) => Confirm();
        CancelButton.Click += (_, _) => Close();
    }

    private void ApplyPreset(int size)
    {
        WidthInput.Value = size;
        HeightInput.Value = size;
    }

    public (int Width, int Height)? Result { get; private set; }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Confirm();
            return;
        }

        base.OnKeyDown(e);
    }

    private void Confirm()
    {
        var width = Math.Clamp((int)Math.Round(WidthInput.Value ?? 32), 1, 512);
        var height = Math.Clamp((int)Math.Round(HeightInput.Value ?? 32), 1, 512);
        Result = (width, height);
        Close();
    }
}
