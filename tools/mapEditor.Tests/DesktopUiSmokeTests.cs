using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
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
        Environment.SetEnvironmentVariable("EOP_EDITOR_DATA_DIR", dataDir);
        Environment.SetEnvironmentVariable("EOP_EDITOR_MOD_DIR", modDir);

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
                                Assert.IsType<MainWindow>(window);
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
