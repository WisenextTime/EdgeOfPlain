using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using EdgeOfPlain.MapEditor.Services;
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

        // Full interactive smoke test is opt-in so headless CI/dev test runs never open a desktop window.
        Exception? failure = null;
        var exitCode = 0;

        var thread = new Thread(() =>
        {
            try
            {
                using var session = EditorSession.Create();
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

        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }
        thread.Start();
        thread.Join();

        if (failure is not null) throw new InvalidOperationException("Desktop UI smoke test failed.", failure);
        Assert.Equal(0, exitCode);
    }
}
