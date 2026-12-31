using System;
using Avalonia.Controls;
using Avalonia.Media;
using EdgeOfPlain.MapEditor.ViewModels;

namespace EdgeOfPlain.MapEditor.Views;

public partial class TilesetEditorWindow : Window
{
    private TilesetEditorViewModel? _viewModel;

    public TilesetEditorWindow()
    {
        InitializeComponent();
    }

    public TilesetEditorWindow(TilesetEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        UpdateUiScale(viewModel.UiScale);
    }

    public void UpdateUiScale(double uiScale)
    {
        ScaleHost.LayoutTransform = uiScale > 0 && Math.Abs(uiScale - 1) > 0.0001
            ? new ScaleTransform(uiScale, uiScale)
            : null;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _viewModel?.Dispose();
        _viewModel = null;
    }
}
