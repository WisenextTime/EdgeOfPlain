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
            UiScaleService.Apply(settings.UiScale);
            LocalizationService.Initialize(settings.Language);

            if (!EditorSession.TryCreate(
                    out var session,
                    out var error,
                    modDirectory: settings.ModDirectory,
                    contentOverrideDirectory: settings.ContentOverrideDirectory))
            {
                // A mod failure is fatal: tell the user, then leave once the dialog is dismissed.
                var dialog = new ModLoadErrorDialog(
                    error!,
                    settings.UiScale,
                    settings.ModDirectory ?? EditorSession.ResolveModDirectory(System.AppContext.BaseDirectory));
                desktop.MainWindow = dialog;
                dialog.Closed += (_, _) => desktop.Shutdown(1);
                base.OnFrameworkInitializationCompleted();
                return;
            }

            var window = new MainWindow();
            var viewModel = new MainViewModel(
                session!,
                new MapFilePicker(window),
                settings,
                new UnsavedChangesPrompt(window));
            window.DataContext = viewModel;
            desktop.Exit += (_, _) => viewModel.DisposeSession();

            desktop.MainWindow = window;

            // A map passed on the command line (or launched by a shell association) opens straight away.
            if (Program.StartupMapPath is { } startupMap)
            {
                Dispatcher.UIThread.Post(
                    async void () => await viewModel.OpenPathAsync(startupMap),
                    DispatcherPriority.Background);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
