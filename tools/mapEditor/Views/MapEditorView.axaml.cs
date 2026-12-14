using System;
using Avalonia.Controls;
using Avalonia.Threading;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.ViewModels;

namespace EdgeOfPlain.MapEditor.Views;

public partial class MapEditorView : UserControl
{
    private MapEditorViewModel? _viewModel;

    public MapEditorView()
    {
        InitializeComponent();

        Canvas.HoverChanged += OnCanvasHoverChanged;
        Canvas.GidPicked += OnCanvasGidPicked;
        Canvas.MapEdited += OnCanvasMapEdited;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.FitRequested -= OnFitRequested;
        }

        _viewModel = DataContext as MapEditorViewModel;

        if (_viewModel is not null)
        {
            _viewModel.FitRequested += OnFitRequested;

            // Layout has not run when the map is first assigned, so fit after the next frame.
            Dispatcher.UIThread.Post(() => Canvas.FitToView(), DispatcherPriority.Background);
        }
    }

    private void OnCanvasHoverChanged(object? sender, TileHoverEventArgs e)
        => _viewModel?.SetHover(e.X, e.Y, e.Inside);

    private void OnCanvasGidPicked(object? sender, ushort gid)
    {
        if (_viewModel is null)
        {
            return;
        }

        _viewModel.SelectGid(gid);
        _viewModel.Tool = MapTool.Paint;
    }

    private void OnCanvasMapEdited(object? sender, EventArgs e) => _viewModel?.ReportEdited();

    private void OnFitRequested(object? sender, EventArgs e) => Canvas.FitToView();
}
