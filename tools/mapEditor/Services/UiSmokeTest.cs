using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.ViewModels;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Dev-only end-to-end check: drives the real window (commands + bindings) and renders frames to
/// disk. Automated pointer injection does not reach the window when it is not the foreground
/// window, so the interactions that matter are exercised through the view models here instead.
/// </summary>
public static class UiSmokeTest
{
    public static bool Requested { get; set; }

    public static string OutputDirectory { get; set; } = AppContext.BaseDirectory;

    private static int _failures;

    public static async Task<int> RunAsync(Window window, MainViewModel viewModel)
    {
        var outputDirectory = OutputDirectory;
        Directory.CreateDirectory(outputDirectory);

        // Preferences are redirected so the check can prove they are written, and so a test run never
        // overwrites the language or scale a real user picked.
        var userSettingsPath = AppSettings.FilePath;
        var scratchSettingsPath = Path.Combine(outputDirectory, "ui-settings.json");
        AppSettings.FilePath = scratchSettingsPath;
        File.Delete(scratchSettingsPath);

        try
        {
            Check(viewModel.IsStartPageOpen, "start page visible at startup");
            await SettleAsync();
            Render(window, Path.Combine(outputDirectory, "ui-start.png"));

            viewModel.SetLanguageCommand.Execute("zh-Hans");
            await SettleAsync();
            Check(LocalizationService.CurrentCode == "zh-Hans", "language command applies zh-Hans");
            Check(
                LocalizationService.Get("Start.Title") == "地图编辑器",
                $"start page title is translated (actual {LocalizationService.Get("Start.Title")})");
            Check(
                viewModel.StatusMessage.Contains("界面语言", StringComparison.Ordinal),
                $"status line confirms the language switch (actual {viewModel.StatusMessage})");
            Check(
                File.Exists(scratchSettingsPath)
                && File.ReadAllText(scratchSettingsPath).Contains("zh-Hans", StringComparison.Ordinal),
                "the language choice is persisted");
            Render(window, Path.Combine(outputDirectory, "ui-zh.png"));

            viewModel.SetUiScaleCommand.Execute("1.25");
            await SettleAsync();
            Check(Math.Abs(viewModel.UiScale - 1.25) < 0.0001, $"scale command applies 125% (actual {viewModel.UiScale})");
            Check(
                window.Content is LayoutTransformControl { LayoutTransform: ScaleTransform { ScaleX: 1.25 } },
                "window content is scaled by the transform");
            Check(
                File.ReadAllText(scratchSettingsPath).Contains("1.25", StringComparison.Ordinal),
                "the interface scale is persisted");
            Render(window, Path.Combine(outputDirectory, "ui-zh-125.png"));

            viewModel.SetUiScaleCommand.Execute("1");
            viewModel.SetLanguageCommand.Execute("en");
            await SettleAsync();
            Check(
                LocalizationService.CurrentCode == "en" && LocalizationService.Get("Start.Title") == "Map Editor",
                "language returns to English");

            viewModel.NewMapCommand.Execute(null);
            await SettleAsync();
            Check(viewModel.IsEditorOpen, "New map command replaces the start page with the editor");
            Check(viewModel.Editor?.Document is not null, "editor exposes a document");
            Check(viewModel.Editor?.Document?.Width == 32, $"new map is 32 wide (actual {viewModel.Editor?.Document?.Width})");
            Check((viewModel.Editor?.Tilesets.Count ?? 0) > 0, "new map picked up tilesets from the content root");
            Render(window, Path.Combine(outputDirectory, "ui-new.png"));

            viewModel.SetLanguageCommand.Execute("zh-Hans");
            await SettleAsync();
            var palette = viewModel.Editor!.Tilesets[0];
            Check(palette.Detail.Contains('块'), $"tileset detail is translated (actual {palette.Detail})");
            Check(
                palette.Tiles[0].ToolTip.Contains("本地", StringComparison.Ordinal),
                $"tile tooltip is translated (actual {palette.Tiles[0].ToolTip})");
            Render(window, Path.Combine(outputDirectory, "ui-new-zh.png"));
            viewModel.SetLanguageCommand.Execute("en");
            await SettleAsync();

            var draft = Path.Combine(outputDirectory, "ui-draft.toml");
            viewModel.Editor!.Document?.Set(3, 4, 5);
            viewModel.Editor.SaveTo(draft);
            Check(File.Exists(draft), "SaveTo writes the map file");
            var reloaded = MapFileService.Load(draft, loadTextures: false);
            Check(reloaded.Get(3, 4) == 5, $"saved map round-trips the painted tile (actual {reloaded.Get(3, 4)})");

            viewModel.CloseMapCommand.Execute(null);
            await SettleAsync();
            Check(viewModel.IsStartPageOpen, "Close map returns to the start page");
            File.Delete(draft);

            if (FindSampleMap() is { } sample)
            {
                viewModel.OpenPathAsync(sample).GetAwaiter().GetResult();
                await SettleAsync();
                Check(viewModel.IsEditorOpen, "Open map loads the sample map");
                Check(viewModel.Editor?.Document?.Width == 64, $"sample map is 64 wide (actual {viewModel.Editor?.Document?.Width})");
                Render(window, Path.Combine(outputDirectory, "ui-sample.png"));

                // Toggling the grid must reach the canvas, which is what makes it repaint immediately.
                var canvas = window.GetVisualDescendants().OfType<TileCanvas>().FirstOrDefault();
                Check(canvas is not null, "editor page hosts the tile canvas");
                if (canvas is not null)
                {
                    var grid = viewModel.Editor!.ShowGrid;
                    viewModel.Editor.ShowGrid = !grid;
                    await SettleAsync();
                    Check(canvas.ShowGrid == !grid, "the grid toggle reaches the canvas");
                    viewModel.Editor.ShowChunkBorders = !viewModel.Editor.ShowChunkBorders;
                    Render(window, Path.Combine(outputDirectory, "ui-chrome-off.png"));
                    viewModel.Editor.ShowGrid = grid;
                    viewModel.Editor.ShowChunkBorders = !viewModel.Editor.ShowChunkBorders;
                    await SettleAsync();
                    Check(canvas.ShowGrid == grid, "the grid toggle restores");

                    viewModel.Editor.Zoom = 32;
                    await SettleAsync();
                    Check(Math.Abs(canvas.Zoom - 32) < 0.01, $"zoom reaches the canvas (actual {canvas.Zoom})");
                    Render(window, Path.Combine(outputDirectory, "ui-zoom100.png"));
                }
            }
        }
        catch (Exception exception)
        {
            _failures++;
            Console.WriteLine($"FAIL exception: {exception}");
        }
        finally
        {
            // Hand the real preferences location back and drop the scratch file.
            AppSettings.FilePath = userSettingsPath;
            File.Delete(scratchSettingsPath);
        }

        Console.WriteLine(_failures == 0 ? "ui       : OK" : $"ui       : {_failures} failure(s)");
        return _failures == 0 ? 0 : 1;
    }

    private static void Check(bool condition, string what)
    {
        if (condition)
        {
            Console.WriteLine($"PASS {what}");
            return;
        }

        _failures++;
        Console.WriteLine($"FAIL {what}");
    }

    private static async Task SettleAsync()
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        await Task.Delay(250);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    private static void Render(Window window, string path)
    {
        var size = new PixelSize(
            Math.Max(1, (int)Math.Round(window.Bounds.Width)),
            Math.Max(1, (int)Math.Round(window.Bounds.Height)));

        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    /// <summary>Walks up from the executable until the repository's sample map shows up.</summary>
    private static string? FindSampleMap()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "res", "Map", "testMap.toml");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
