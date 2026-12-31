using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using EdgeOfPlain.MapEditor.Services;
using EdgeOfPlain.MapEditor.ViewModels;

namespace EdgeOfPlain.MapEditor.Views;

public partial class MainWindow : Window
{
    private bool _closeConfirmed;
    private bool _closeRequestInFlight;

    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnAddTilesetMenuClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || viewModel.Editor is not { } editor)
        {
            return;
        }

        var available = editor.ListAvailableTilesets();
        if (available.Count == 0)
        {
            viewModel.StatusMessage = LocalizationService.Get("Status.NoMoreTilesets");
            return;
        }

        var panel = new StackPanel { Spacing = 2, MinWidth = 180 };
        var scaled = new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(viewModel.UiScale, viewModel.UiScale),
            Child = panel,
        };
        var flyout = new Flyout { Content = scaled };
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
                editor.AddTileset(tilesetId);
                flyout.Hide();
            };
            panel.Children.Add(button);
        }

        flyout.ShowAt(this);
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (e.Cancel || _closeConfirmed
            || DataContext is not MainViewModel viewModel
            || !viewModel.HasUnsavedChanges)
        {
            return;
        }

        e.Cancel = true;
        if (_closeRequestInFlight)
        {
            return;
        }

        _closeRequestInFlight = true;
        try
        {
            if (await viewModel.ConfirmCloseAsync())
            {
                _closeConfirmed = true;
                Close();
            }
        }
        finally
        {
            _closeRequestInFlight = false;
        }
    }
}
