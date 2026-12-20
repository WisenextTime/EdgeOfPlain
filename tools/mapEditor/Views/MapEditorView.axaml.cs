using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.ViewModels;
using TriggerLayerViewModel = EdgeOfPlain.MapEditor.ViewModels.Triggers.TriggerLayerViewModel;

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
        Canvas.RegionSelected += OnCanvasRegionSelected;
        Canvas.RegionMoved += OnCanvasRegionMoved;
        Canvas.RegionPlaced += OnCanvasRegionPlaced;
        Canvas.RegionPlacementCancelled += OnCanvasRegionPlacementCancelled;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.FitRequested -= OnFitRequested;
            _viewModel.TriggerLayer.PropertyChanged -= OnTriggerLayerPropertyChanged;
        }

        _viewModel = DataContext as MapEditorViewModel;

        if (_viewModel is not null)
        {
            _viewModel.FitRequested += OnFitRequested;
            _viewModel.TriggerLayer.PropertyChanged += OnTriggerLayerPropertyChanged;

            // Layout has not run when the map is first assigned, so fit after the next frame.
            Dispatcher.UIThread.Post(() => Canvas.FitToView(), DispatcherPriority.Background);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _viewModel?.TriggerLayer.IsPlacingRegion == true)
        {
            _viewModel.TriggerLayer.CancelRegionPlacement();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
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

    private void OnCanvasRegionSelected(object? sender, string id) => _viewModel?.TriggerLayer.SelectRegion(id);

    private void OnCanvasRegionMoved(object? sender, RegionMoveEventArgs e)
        => _viewModel?.TriggerLayer.MoveRegion(e.RegionId, e.X, e.Y);

    private void OnCanvasRegionPlaced(object? sender, RegionPlacementEventArgs e)
        => _viewModel?.TriggerLayer.PlaceRegionAt(e.X, e.Y);

    private void OnCanvasRegionPlacementCancelled(object? sender, EventArgs e)
        => _viewModel?.TriggerLayer.CancelRegionPlacement();

    private void OnTriggerLayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TriggerLayerViewModel.IsPlacingRegion)
            && _viewModel?.TriggerLayer.IsPlacingRegion == true)
        {
            // Put keyboard focus on the canvas so Esc and pointer interactions land on the map.
            Dispatcher.UIThread.Post(() => Canvas.Focus(), DispatcherPriority.Input);
        }
    }

    private void OnFitRequested(object? sender, EventArgs e) => Canvas.FitToView();
}
