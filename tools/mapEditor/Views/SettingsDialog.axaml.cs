using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor.Views;

public readonly record struct EditorSettingsResult(string LanguageCode, double UiScale, int ChunkSize);

public partial class SettingsDialog : Window
{
    public const double BaseWidth = 480;

    private bool _syncingScale;

    public SettingsDialog()
        : this(LocalizationService.CurrentCode, 1, TileCanvas.DefaultChunkSize)
    {
    }

    public SettingsDialog(string languageCode, double uiScale, int chunkSize)
    {
        InitializeComponent();

        var scale = UiScaleService.Clamp(uiScale);
        Title = LocalizationService.Get("Dialog.SettingsTitle");

        var languages = LocalizationService.Languages;
        LanguageInput.ItemsSource = languages.Select(option => option.NativeName).ToList();
        var selectedIndex = 0;
        for (var i = 0; i < languages.Count; i++)
        {
            if (string.Equals(languages[i].Code, languageCode, StringComparison.OrdinalIgnoreCase))
            {
                selectedIndex = i;
                break;
            }
        }

        LanguageInput.SelectedIndex = selectedIndex;

        var initialPercent = Math.Round(scale * 100);
        UiScaleSlider.Value = initialPercent;
        UiScaleInput.Value = (decimal)initialPercent;

        UiScaleSlider.ValueChanged += (_, e) =>
        {
            if (_syncingScale)
            {
                return;
            }

            _syncingScale = true;
            UiScaleInput.Value = (decimal)Math.Round(e.NewValue);
            _syncingScale = false;
        };

        UiScaleInput.ValueChanged += (_, e) =>
        {
            if (_syncingScale || e.NewValue is not { } value)
            {
                return;
            }

            _syncingScale = true;
            UiScaleSlider.Value = Math.Clamp((double)value, 80, 150);
            _syncingScale = false;
        };

        ChunkSizeInput.Value = Math.Clamp(chunkSize, TileCanvas.MinChunkSize, TileCanvas.MaxChunkSize);

        Width = Math.Round(BaseWidth * scale);
        if (Math.Abs(scale - 1) > 0.0001)
        {
            ScaleHost.LayoutTransform = new ScaleTransform(scale, scale);
        }

        OkButton.Click += (_, _) => Confirm();
        CancelButton.Click += (_, _) => Close();
    }

    public EditorSettingsResult? Result { get; private set; }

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
        var languages = LocalizationService.Languages;
        var languageIndex = LanguageInput.SelectedIndex;
        var languageCode = languageIndex >= 0 && languageIndex < languages.Count
            ? languages[languageIndex].Code
            : LocalizationService.CurrentCode;
        var uiScale = UiScaleService.Clamp((double)(UiScaleInput.Value ?? 100m) / 100.0);
        var chunkSize = Math.Clamp(
            (int)Math.Round(ChunkSizeInput.Value ?? TileCanvas.DefaultChunkSize),
            TileCanvas.MinChunkSize,
            TileCanvas.MaxChunkSize);

        Result = new EditorSettingsResult(languageCode, uiScale, chunkSize);
        Close();
    }
}
