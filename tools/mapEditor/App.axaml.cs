using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using EdgeOfPlain.MapEditor.Services;
using EdgeOfPlain.MapEditor.ViewModels;
using EdgeOfPlain.MapEditor.Views;

namespace EdgeOfPlain.MapEditor;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Preferences have to be applied before the first window is loaded, because the window XAML
            // resolves its texts through {DynamicResource} and its scale through the view model.
            var settings = AppSettings.Load();
            LocalizationService.Initialize(settings.Language);

            var window = new MainWindow();
            var viewModel = new MainViewModel(new MapFilePicker(window), settings);
            window.DataContext = viewModel;

            desktop.MainWindow = window;

            // A map passed on the command line (or launched by a shell association) opens straight away.
            if (Program.StartupMapPath is { } startupMap)
            {
                Dispatcher.UIThread.Post(
                    async () => await viewModel.OpenPathAsync(startupMap),
                    DispatcherPriority.Background);
            }

            if (UiSmokeTest.Requested)
            {
                Dispatcher.UIThread.Post(
                    async () =>
                    {
                        await Task.Delay(800);
                        var exitCode = await UiSmokeTest.RunAsync(window, viewModel);
                        desktop.Shutdown(exitCode);
                    },
                    DispatcherPriority.Background);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
