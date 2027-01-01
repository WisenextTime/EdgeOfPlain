using System;
using System.Linq;
using Avalonia;

namespace EdgeOfPlain.MapEditor;

public static class Program
{
    /// <summary>Map passed on the command line, opened once the window exists.</summary>
    public static string? StartupMapPath { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        StartupMapPath = args.FirstOrDefault(argument =>
            !argument.StartsWith('-') &&
            (argument.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
             argument.EndsWith(".jsonc", StringComparison.OrdinalIgnoreCase)));

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
