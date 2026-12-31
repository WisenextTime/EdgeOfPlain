using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdgeOfPlain.MapEditor.Services;
using EdgeOfPlain.MapEditor.ViewModels;
using EdgeOfPlain.MapEditor.Views;
using Xunit;

namespace EdgeOfPlain.MapEditor.Tests;

public sealed class DesktopUiSmokeTests
{
    [Fact]
    public void DesktopSmokeTest_RunsWhenExplicitlyEnabled()
    {
        if (Environment.GetEnvironmentVariable("EOP_RUN_UI_SMOKE") != "1")
        {
            return;
        }

        // Full interactive smoke test is opt-in so headless dev test runs never open a desktop window.
        Exception? failure = null;
        var exitCode = 0;
        var tempRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EdgeOfPlain.MapEditorSmoke", Guid.NewGuid().ToString("N"));
        var dataDir = System.IO.Path.Combine(tempRoot, "data");
        var modDir = System.IO.Path.Combine(tempRoot, "mods");
        System.IO.Directory.CreateDirectory(dataDir);
        System.IO.Directory.CreateDirectory(modDir);

        var previousDataDir = Environment.GetEnvironmentVariable("EOP_EDITOR_DATA_DIR");
        var previousModDir = Environment.GetEnvironmentVariable("EOP_EDITOR_MOD_DIR");
        var previousSettingsPath = AppSettings.FilePath;
        Environment.SetEnvironmentVariable("EOP_EDITOR_DATA_DIR", dataDir);
        Environment.SetEnvironmentVariable("EOP_EDITOR_MOD_DIR", modDir);
        AppSettings.FilePath = System.IO.Path.Combine(tempRoot, "settings.json");

        var thread = new Thread(() =>
        {
            try
            {
                var app = Program.BuildAvaloniaApp();
                app.AfterSetup(builder =>
                {
                    if (builder.Instance?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                    {
                        Dispatcher.UIThread.Post(async void () =>
                        {
                            try
                            {
                                await Task.Delay(500);
                                var window = desktop.MainWindow;
                                Assert.NotNull(window);
                                var mainWindow = Assert.IsType<MainWindow>(window);
                                var vm = Assert.IsType<MainViewModel>(mainWindow.DataContext);

                                var menu = mainWindow.GetVisualDescendants().OfType<Menu>().FirstOrDefault();
                                Assert.NotNull(menu);
                                var topItem = menu.Items.OfType<MenuItem>().FirstOrDefault();
                                Assert.NotNull(topItem);
                                var childItem = topItem.Items.OfType<MenuItem>().FirstOrDefault();
                                Assert.NotNull(childItem);

                                vm.ApplySettings(LocalizationService.CurrentCode, 1.5, 32);
                                await Task.Delay(50);
                                Assert.True(
                                    Math.Abs(childItem.FontSize - 18.75) < 0.01,
                                    $"Expected dropdown MenuItem.FontSize=18.75 at 150%, got {childItem.FontSize}");

                                var mapSizeDialog = new MapSizeDialog("Test", 128, 128, 1.5);
                                Assert.Equal(Math.Round(MapSizeDialog.BaseWidth * 1.5), mapSizeDialog.Width);
                                mapSizeDialog.Close();

                                var settingsDialog = new SettingsDialog("en", 1.5, 24);
                                Assert.Equal(Math.Round(SettingsDialog.BaseWidth * 1.5), settingsDialog.Width);
                                settingsDialog.Close();

                                vm.ApplySettings(LocalizationService.CurrentCode, 0.8, 32);
                                await Task.Delay(50);
                                Assert.True(
                                    Math.Abs(childItem.FontSize - 10.0) < 0.01,
                                    $"Expected dropdown MenuItem.FontSize=10.0 at 80%, got {childItem.FontSize}");

                                vm.ApplySettings(LocalizationService.CurrentCode, 1.0, 32);
                                await Task.Delay(50);
                                Assert.True(
                                    Math.Abs(childItem.FontSize - 12.5) < 0.01,
                                    $"Expected dropdown MenuItem.FontSize=12.5 at 100%, got {childItem.FontSize}");

                                exitCode = 0;
                            }
                            catch (Exception ex)
                            {
                                failure = ex;
                                exitCode = 1;
                            }
                            finally
                            {
                                desktop.Shutdown(exitCode);
                            }
                        }, DispatcherPriority.Background);
                    }
                });

                exitCode = app.StartWithClassicDesktopLifetime([]);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        try
        {
            if (OperatingSystem.IsWindows())
            {
                thread.SetApartmentState(ApartmentState.STA);
            }
            thread.Start();
            thread.Join();
        }
        finally
        {
            Environment.SetEnvironmentVariable("EOP_EDITOR_DATA_DIR", previousDataDir);
            Environment.SetEnvironmentVariable("EOP_EDITOR_MOD_DIR", previousModDir);
            AppSettings.FilePath = previousSettingsPath;
            try
            {
                if (System.IO.Directory.Exists(tempRoot))
                    System.IO.Directory.Delete(tempRoot, recursive: true);
            }
            catch
            {
                // Best effort cleanup for temp smoke directory.
            }
        }

        if (failure is not null) throw new InvalidOperationException("Desktop UI smoke test failed.", failure);
        Assert.Equal(0, exitCode);
    }
}
