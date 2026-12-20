using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using EdgeOfPlain.MapEditor.Services;
using TriggerItemViewModel = EdgeOfPlain.MapEditor.ViewModels.Triggers.TriggerItemViewModel;
using TriggerLayerViewModel = EdgeOfPlain.MapEditor.ViewModels.Triggers.TriggerLayerViewModel;

namespace EdgeOfPlain.MapEditor.Views;

public partial class TriggerPanelView : UserControl
{
    public TriggerPanelView()
    {
        InitializeComponent();
    }

    private void OnAddRegionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not TriggerLayerViewModel layer) return;
        ShowOptions(button, layer.Catalog.GetRegionShapes(), option => layer.BeginRegionPlacement(option.Discriminator), layer.UiScale);
    }

    private void OnAddEventClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not TriggerItemViewModel trigger) return;
        ShowOptions(button, trigger.Layer.Catalog.GetEvents(), option => trigger.AddEvent(option.Type), trigger.Layer.UiScale);
    }

    private void OnAddConditionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not TriggerItemViewModel trigger) return;
        ShowOptions(button, trigger.Layer.Catalog.GetConditions(), option => trigger.AddCondition(option.Type), trigger.Layer.UiScale);
    }

    private void OnAddActionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not TriggerItemViewModel trigger) return;
        ShowOptions(button, trigger.Layer.Catalog.GetActions(), option => trigger.AddAction(option.Type), trigger.Layer.UiScale);
    }

    private static void ShowOptions(
        Button anchor,
        IReadOnlyList<TriggerTypeOption> options,
        Action<TriggerTypeOption> pick,
        double uiScale)
    {
        var panel = new StackPanel { Spacing = 2, MinWidth = 140 };
        // Flyouts live in their own popup top level, outside the window's LayoutTransformControl,
        // so they apply the interface scale themselves.
        var scaled = new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(uiScale, uiScale),
            Child = panel,
        };
        var flyout = new Flyout { Content = scaled };
        ControlTheme? theme = null;
        if (Application.Current is { } app && app.TryFindResource("ToolButton", out var themeResource))
        {
            theme = themeResource as ControlTheme;
        }

        foreach (var option in options)
        {
            var item = option;
            var entry = new Button
            {
                Content = item.Label,
                Theme = theme,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Height = 28,
                FontSize = 12,
                Padding = new Thickness(8, 0),
                Margin = new Thickness(0, 1),
            };
            entry.Click += (_, _) =>
            {
                pick(item);
                flyout.Hide();
            };
            panel.Children.Add(entry);
        }

        flyout.ShowAt(anchor);
    }
}
