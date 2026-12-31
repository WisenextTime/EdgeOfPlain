using System;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;
using EdgeOfPlain.MapEditor.ViewModels;
using TriggerLayerViewModel = EdgeOfPlain.MapEditor.ViewModels.Triggers.TriggerLayerViewModel;

namespace EdgeOfPlain.MapEditor.Views;

public partial class MapEditorView : UserControl
{
    private MapEditorViewModel? _viewModel;
    private GridLength _savedLeftWidth = new(252);
    private GridLength _savedRightWidth = new(356);

    public MapEditorView()
    {
        InitializeComponent();

        Canvas.HoverChanged += OnCanvasHoverChanged;
        Canvas.GidPicked += OnCanvasGidPicked;
        Canvas.GidQuickPicked += OnCanvasGidQuickPicked;
        Canvas.ShapePreviewChanged += OnCanvasShapePreviewChanged;
        Canvas.MapEdited += OnCanvasMapEdited;
        Canvas.TileBatchCommitted += OnCanvasTileBatchCommitted;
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
            _viewModel.PropertyChanged -= OnEditorViewModelPropertyChanged;
            _viewModel.FitRequested -= OnFitRequested;
            _viewModel.TriggerLayer.PropertyChanged -= OnTriggerLayerPropertyChanged;
        }

        _viewModel = DataContext as MapEditorViewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnEditorViewModelPropertyChanged;
            _viewModel.FitRequested += OnFitRequested;
            _viewModel.TriggerLayer.PropertyChanged += OnTriggerLayerPropertyChanged;
            SyncPanelColumnVisibility(0, _viewModel.ShowTilesetPanel, ref _savedLeftWidth);
            SyncPanelColumnVisibility(4, _viewModel.ShowTriggerPanel, ref _savedRightWidth);

            // Layout has not run when the map is first assigned, so fit after the next frame.
            Dispatcher.UIThread.Post(() => Canvas.FitToView(), DispatcherPriority.Background);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_viewModel?.TriggerLayer.IsPlacingRegion == true)
            {
                _viewModel.TriggerLayer.CancelRegionPlacement();
                e.Handled = true;
                return;
            }

            if (Canvas.CancelActiveShape())
            {
                e.Handled = true;
                return;
            }
        }

        if (_viewModel is not null && e.KeyModifiers == KeyModifiers.None && !IsTextInputFocused(e.Source))
        {
            switch (e.Key)
            {
                case Key.B or Key.D1:
                    _viewModel.Tool = MapTool.Paint;
                    e.Handled = true;
                    return;
                case Key.E or Key.D2:
                    _viewModel.Tool = MapTool.Erase;
                    e.Handled = true;
                    return;
                case Key.G or Key.D3:
                    _viewModel.Tool = MapTool.Fill;
                    e.Handled = true;
                    return;
                case Key.I or Key.D4:
                    _viewModel.Tool = MapTool.Pick;
                    e.Handled = true;
                    return;
                case Key.L or Key.D5:
                    _viewModel.Tool = MapTool.Line;
                    e.Handled = true;
                    return;
                case Key.R or Key.D6:
                    _viewModel.Tool = MapTool.Rectangle;
                    e.Handled = true;
                    return;
                case Key.O or Key.D7:
                    _viewModel.Tool = MapTool.Ellipse;
                    e.Handled = true;
                    return;
                case Key.OemOpenBrackets:
                    _viewModel.DecreaseBrushSizeCommand.Execute(null);
                    e.Handled = true;
                    return;
                case Key.OemCloseBrackets:
                    _viewModel.IncreaseBrushSizeCommand.Execute(null);
                    e.Handled = true;
                    return;
                case Key.F:
                    if (_viewModel.IsShapeFillable)
                    {
                        _viewModel.ToggleFillShapesCommand.Execute(null);
                        e.Handled = true;
                        return;
                    }

                    break;
            }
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

    private void OnCanvasGidQuickPicked(object? sender, ushort gid)
        => _viewModel?.SelectGid(gid);

    private void OnCanvasShapePreviewChanged(object? sender, ShapePreviewEventArgs e)
        => _viewModel?.SetShapePreview(e.Active, e.Width, e.Height);

    private void OnEditorViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_viewModel is null)
        {
            return;
        }

        if (e.PropertyName == nameof(MapEditorViewModel.ShowTilesetPanel))
        {
            SyncPanelColumnVisibility(0, _viewModel.ShowTilesetPanel, ref _savedLeftWidth);
        }
        else if (e.PropertyName == nameof(MapEditorViewModel.ShowTriggerPanel))
        {
            SyncPanelColumnVisibility(4, _viewModel.ShowTriggerPanel, ref _savedRightWidth);
        }
    }

    private void SyncPanelColumnVisibility(int columnIndex, bool isVisible, ref GridLength savedWidth)
    {
        var column = WorkspaceGrid.ColumnDefinitions[columnIndex];
        if (!isVisible)
        {
            if (column.Width.Value > 0)
            {
                savedWidth = column.Width;
            }

            column.Width = new GridLength(0);
        }
        else if (column.Width.Value <= 0)
        {
            column.Width = savedWidth.Value > 0 ? savedWidth : new GridLength(columnIndex == 0 ? 252 : 356);
        }
    }

    private bool IsTextInputFocused(object? source)
    {
        if (IsTextInputAncestor(source as Visual))
        {
            return true;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        return IsTextInputAncestor(focused);
    }

    private static bool IsTextInputAncestor(Visual? visual)
    {
        for (var current = visual; current is not null; current = current.GetVisualParent())
        {
            if (current is TextBox or NumericUpDown or AutoCompleteBox)
            {
                return true;
            }
        }

        return false;
    }

    private void OnCanvasMapEdited(object? sender, EventArgs e) => _viewModel?.ReportEdited();

    private void OnCanvasTileBatchCommitted(object? sender, IReadOnlyList<TileCellChange> changes)
        => _viewModel?.RecordTileBatch(changes);

    private void OnAddTilesetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button anchor || _viewModel is null)
        {
            return;
        }

        var available = _viewModel.ListAvailableTilesets();
        var panel = new StackPanel { Spacing = 2, MinWidth = 160 };
        var scaled = new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(_viewModel.UiScale, _viewModel.UiScale),
            Child = panel,
        };
        var flyout = new Flyout { Content = scaled };

        if (available.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = LocalizationService.Get("Status.NoMoreTilesets"),
                FontSize = 11.5,
                Margin = new Thickness(6, 4),
            });
            flyout.ShowAt(anchor);
            return;
        }

        ControlTheme? theme = null;
        if (Application.Current is { } app && app.TryFindResource("ToolButton", out var themeResource))
        {
            theme = themeResource as ControlTheme;
        }

        foreach (var id in available)
        {
            var tilesetId = id;
            var button = new Button
            {
                Content = tilesetId,
                Theme = theme,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Height = 28,
                FontSize = 12,
                Padding = new Thickness(8, 0),
            };
            button.Click += (_, _) =>
            {
                _viewModel.AddTileset(tilesetId);
                flyout.Hide();
            };
            panel.Children.Add(button);
        }

        flyout.ShowAt(anchor);
    }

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
