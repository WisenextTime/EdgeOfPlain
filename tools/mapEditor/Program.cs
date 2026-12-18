using System;
using System.IO;
using System.Linq;
using Avalonia;
using EdgeOfPlain.MapEditor.Services;

namespace EdgeOfPlain.MapEditor;

public static class Program
{
    /// <summary>Map passed on the command line, opened once the window exists.</summary>
    public static string? StartupMapPath { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] is "--selftest" or "-t")
        {
            if (!EditorBootstrap.TryInitialize(out var error))
            {
                Console.Error.WriteLine(error);
                return 1;
            }

            return MapSelfTest.Run(args.Skip(1).ToArray());
        }

        if (args.Length > 0 && args[0] is "--tools" or "-T")
        {
            if (!EditorBootstrap.TryInitialize(out var error))
            {
                Console.Error.WriteLine(error);
                return 1;
            }

            return MapSelfTest.Run(["--tools"]);
        }

        if (args.Length > 0 && args[0] is "--uitest" or "-U")
        {
            UiSmokeTest.Requested = true;
            UiSmokeTest.OutputDirectory = args.Length > 1
                ? args[1]
                : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".export");
        }

        StartupMapPath = args.FirstOrDefault(argument => !argument.StartsWith('-') && argument.EndsWith(".toml", StringComparison.OrdinalIgnoreCase));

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
