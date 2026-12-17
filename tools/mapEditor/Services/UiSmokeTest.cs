using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdgeOfPlain.Core.Content.Triggers.Actions;
using EdgeOfPlain.Core.Content.Triggers.Conditions;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.ViewModels;
using EdgeOfPlain.MapEditor.Views;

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

            var layer = viewModel.Editor!.TriggerLayer;
            Check(
                window.GetVisualDescendants().OfType<TriggerPanelView>().Any(),
                "editor page hosts the trigger panel");
            Check(
                layer.Regions.Count == 0 && layer.Variables.Count == 0 && layer.Triggers.Count == 0,
                "new map starts with an empty trigger layer");
            Check(!layer.HasIssues, "empty trigger layer has no validation issues");

            viewModel.SetUiScaleCommand.Execute("1.25");
            await SettleAsync();
            Check(
                Math.Abs(viewModel.Editor!.UiScale - 1.25) < 0.0001
                && Math.Abs(layer.UiScale - 1.25) < 0.0001,
                "interface scale reaches the editor and the trigger add menus");
            viewModel.SetUiScaleCommand.Execute("1");
            await SettleAsync();

            layer.AddRegionCommand.Execute(null);
            var spawnPoint = layer.Regions[0];
            spawnPoint.Id = "spawn";
            spawnPoint.PositionX = 64m;
            spawnPoint.PositionY = 32m;
            layer.AddRegionCommand.Execute(null);
            var zone = layer.Regions[1];
            zone.Id = "zone";
            zone.ShapeIndex = 1;
            zone.SizeX = 128m;
            zone.SizeY = 96m;

            layer.AddVariableCommand.Execute(null);
            var variable = layer.Variables[0];
            variable.Id = "flag";
            variable.BoolValue = true;

            layer.AddTriggerCommand.Execute(null);
            var trigger = layer.Triggers[0];
            trigger.Id = "start";
            trigger.ModeIndex = 1;
            await SettleAsync();
            var addButtonLabels = window.GetVisualDescendants().OfType<Button>()
                .Select(button => button.Content as string)
                .ToList();
            Check(
                addButtonLabels.Contains(LocalizationService.Get("Trigger.AddCondition"))
                && addButtonLabels.Contains(LocalizationService.Get("Trigger.AddAction"))
                && addButtonLabels.Contains(LocalizationService.Get("Trigger.AddEvent")),
                "trigger panel shows one add button each for events, conditions and actions");
            Check(
                !addButtonLabels.Contains(LocalizationService.Get("Trigger.Event.MapStart"))
                && !addButtonLabels.Contains(LocalizationService.Get("Trigger.Event.Never")),
                "trigger panel no longer shows fixed built-in event buttons");
            Render(window, Path.Combine(outputDirectory, "ui-trigger-add.png"));
            trigger.AddCondition();
            trigger.Conditions[0].Variable = "flag";
            trigger.AddAction("spawnUnit");
            var spawnAction = trigger.Actions[0];
            var spawnEntity = spawnAction.Properties.Single(property => property.Name == "Entity");
            var spawnAt = spawnAction.Properties.Single(property => property.Name == "At");
            Check(
                spawnEntity.IsReference && spawnEntity.ReferenceKind == MapReferenceKind.Entity
                && spawnEntity.ReferenceOptions.Contains("testUnit"),
                "spawn action entity is a dropdown of content entities");
            Check(
                spawnAt.IsReference && spawnAt.ReferenceKind == MapReferenceKind.PointRegion
                && spawnAt.ReferenceOptions.Contains("spawn") && !spawnAt.ReferenceOptions.Contains("zone"),
                "spawn action position is a dropdown of point regions only");
            spawnEntity.ReferenceValue = "testUnit";
            spawnAt.ReferenceValue = "spawn";
            trigger.AddAction("setVariable");
            trigger.Actions[1].Variable = "flag";
            trigger.Actions[1].BoolValue = true;
            trigger.AddEvent(typeof(EnterEventDef));
            var enterEvent = trigger.Events[^1];
            var enterRegion = enterEvent.Properties.Single(property => property.Name == "Region");
            Check(
                enterRegion.IsReference && enterRegion.ReferenceKind == MapReferenceKind.Region
                && enterRegion.ReferenceOptions.Contains("zone"),
                "enter event region is a dropdown of all regions");
            enterRegion.ReferenceValue = "zone";
            await SettleAsync();
            var firstRegionCombo = window.GetVisualDescendants().OfType<ComboBox>()
                .FirstOrDefault(combo => ReferenceEquals(combo.DataContext, enterRegion));
            Check(
                firstRegionCombo?.SelectedItem as string == "zone",
                $"reference dropdown initially displays the selected region (actual {firstRegionCombo?.SelectedItem ?? "<null>"})");

            // Mod-defined condition/action types are what the add menus must list, and the generic
            // property editor must be able to edit their fields.
            if (!TriggerTypeCatalog.GetConditions().Any(option => option.Type == typeof(TestCounterConditionDef)))
            {
                MapSchemaRegistry.RegisterType(typeof(TestCounterConditionDef));
            }

            if (!TriggerTypeCatalog.GetActions().Any(option => option.Type == typeof(TestCounterActionDef)))
            {
                MapSchemaRegistry.RegisterType(typeof(TestCounterActionDef));
            }

            Check(
                TriggerTypeCatalog.GetConditions().Any(option => option.Type == typeof(TestCounterConditionDef)),
                "a registered condition type appears in the add menu");
            Check(
                TriggerTypeCatalog.GetActions().Any(option => option.Type == typeof(TestCounterActionDef)),
                "a registered action type appears in the add menu");
            Check(
                TriggerTypeCatalog.GetEvents().Any(option =>
                    option.Type == typeof(MapStartEventDef)
                    && option.Label == LocalizationService.Get("Trigger.Event.MapStart"))
                && TriggerTypeCatalog.GetEvents().Any(option =>
                    option.Type == typeof(NeverEventDef)
                    && option.Label == LocalizationService.Get("Trigger.Event.Never")),
                "built-in event labels are localized in the add menu");
            Check(
                TriggerTypeCatalog.GetRegionShapes().Count == 3,
                $"the shape menu lists the three region shapes (actual {TriggerTypeCatalog.GetRegionShapes().Count})");
            Check(
                TriggerTypeCatalog.GetConditions().Any(option =>
                    option.Type == typeof(VariableCompareConditionDef)
                    && option.Label == LocalizationService.Get("Trigger.Condition.VariableCompare")),
                "built-in condition labels are localized");

            trigger.AddCondition(typeof(TestCounterConditionDef));
            var customCondition = trigger.Conditions[^1];
            Check(
                !customCondition.IsVariableCompare && customCondition.Properties.Any(property => property.Name == "Threshold")
                && customCondition.Properties.Any(property => property.Name == "Label")
                && customCondition.Properties.Any(property => property.Name == "Flag"),
                "a custom condition gets the generic property editor");
            customCondition.Properties.Single(property => property.Name == "Threshold").NumberValue = 7m;
            customCondition.Properties.Single(property => property.Name == "Label").TextValue = "custom";
            customCondition.Properties.Single(property => property.Name == "Flag").BoolValue = true;
            Check(
                customCondition.Def is TestCounterConditionDef { Threshold: 7, Label: "custom", Flag: true },
                "the generic property editor writes back to the definition");

            trigger.AddAction(typeof(TestCounterActionDef));
            var customAction = trigger.Actions[^1];
            Check(
                customAction.IsCustom && !customAction.IsSpawnUnit && !customAction.IsSetVariable && !customAction.IsCallTrigger
                && customAction.Properties.Any(property => property.Name == "Amount"),
                "a custom action gets the generic property editor");
            customAction.Properties.Single(property => property.Name == "Amount").NumberValue = 9m;
            customAction.Properties.Single(property => property.Name == "Message").TextValue = "hello";

            trigger.AddAction("callTrigger");
            var temporaryCall = trigger.Actions[^1];
            var callTarget = temporaryCall.Properties.Single(property => property.Name == "Trigger");
            Check(
                callTarget.IsReference && callTarget.ReferenceKind == MapReferenceKind.Trigger
                && callTarget.ReferenceOptions.Contains("start"),
                "call trigger target is a dropdown of triggers");
            trigger.RemoveAction(temporaryCall);

            trigger.AddEvent(typeof(NeverEventDef));
            Check(
                trigger.Events.Count == 3
                && trigger.Events[2].Def is NeverEventDef
                && trigger.Events[2].Display == LocalizationService.Get("Trigger.Event.Never"),
                "the event add method adds the type picked from the menu");

            zone.Id = "zone_renamed";
            Check(
                enterRegion.ReferenceValue == "zone_renamed"
                && enterRegion.ReferenceOptions.Contains("zone_renamed"),
                "renaming a region updates reference fields and their options");
            zone.Id = "zone";

            Check(!layer.HasIssues, $"custom types do not raise validation issues (actual {string.Join(" | ", layer.Issues)})");
            layer.Validate();
            Check(!layer.HasIssues, $"custom types pass validation (actual {string.Join(" | ", layer.Issues)})");
            await SettleAsync();

            Check(
                layer.Regions.Count == 2 && layer.Variables.Count == 1 && layer.Triggers.Count == 1,
                "trigger panel edits regions, variables and triggers");
            Check(
                !layer.HasIssues,
                $"valid trigger layer reports no issues (actual {string.Join(" | ", layer.Issues)})");
            var regionCombo = window.GetVisualDescendants().OfType<ComboBox>()
                .FirstOrDefault(combo => ReferenceEquals(combo.DataContext, enterRegion));
            Check(
                regionCombo?.SelectedItem as string == "zone",
                $"reference dropdown displays the selected region (actual {regionCombo?.SelectedItem ?? "<null>"})");
            var draftCanvas = window.GetVisualDescendants().OfType<TileCanvas>().FirstOrDefault();
            Check(
                draftCanvas is not null && draftCanvas.SelectedRegionId == layer.SelectedRegionId
                && draftCanvas.SelectedRegionId == "zone",
                $"canvas follows the selected region (actual {draftCanvas?.SelectedRegionId})");
            Check(
                draftCanvas is not null && draftCanvas.RegionsVersion > 0 && draftCanvas.ShowRegions,
                "canvas receives the region overlay state");
            layer.BeginRegionPlacement("rect");
            await SettleAsync();
            Check(
                layer.IsPlacingRegion && layer.PendingRegionShapeKind == "rect"
                && draftCanvas is not null && draftCanvas.IsPlacingRegion
                && draftCanvas.PendingRegionShapeKind == "rect",
                "choosing a region enters click-to-place mode on the canvas");
            Render(window, Path.Combine(outputDirectory, "ui-region-placement.png"));
            layer.PlaceRegionAt(320, 160);
            var placedRegion = layer.Regions[^1];
            var placedShape = placedRegion.Def.Shape as RectRegionShapeDef;
            Check(
                layer.Regions.Count == 3 && !layer.IsPlacingRegion
                && placedShape is not null
                && Math.Abs((double)(decimal)placedShape.Position.X - 288) < 0.001
                && Math.Abs((double)(decimal)placedShape.Position.Y - 128) < 0.001
                && Math.Abs((double)(decimal)placedShape.Size.X - 64) < 0.001
                && Math.Abs((double)(decimal)placedShape.Size.Y - 64) < 0.001,
                $"clicking the map creates a rectangle region centred on that point (count {layer.Regions.Count}, shape {placedRegion.Def.Shape}, position {placedShape?.Position}, size {placedShape?.Size}, placing {layer.IsPlacingRegion})");
            var regionVersion = draftCanvas!.RegionsVersion;
            layer.MoveRegion(placedRegion.Def.Id, 400, 200);
            Check(
                placedShape is not null
                && Math.Abs((double)(decimal)placedShape.Position.X - 400) < 0.001
                && Math.Abs((double)(decimal)placedShape.Position.Y - 200) < 0.001
                && draftCanvas.RegionsVersion > regionVersion,
                $"dragging a region moves its position and repaints the overlay (position {placedShape?.Position}, version {regionVersion}->{draftCanvas.RegionsVersion})");
            layer.BeginRegionPlacement("circle");
            layer.CancelRegionPlacementCommand.Execute(null);
            Check(
                !layer.IsPlacingRegion && layer.PendingRegionShapeKind == "point"
                && !draftCanvas.IsPlacingRegion,
                "cancelling region placement leaves the mode");
            layer.RemoveRegionCommand.Execute(null);
            Check(
                layer.Regions.Count == 2 && layer.SelectedRegionId == "zone",
                "removing the temporary placed region restores the region list");
            layer.SetSectionCommand.Execute("Triggers");
            await SettleAsync();
            Render(window, Path.Combine(outputDirectory, "ui-trigger.png"));

            var draft = Path.Combine(outputDirectory, "ui-draft.toml");
            viewModel.Editor!.Document?.Set(3, 4, 5);
            viewModel.Editor.SaveTo(draft);
            Check(File.Exists(draft), "SaveTo writes the map file");
            var reloaded = MapFileService.Load(draft, loadTextures: false);
            Check(reloaded.Get(3, 4) == 5, $"saved map round-trips the painted tile (actual {reloaded.Get(3, 4)})");
            Check(
                reloaded.Regions.Count == 2 && reloaded.Regions[1] is { Id: "zone", Shape: RectRegionShapeDef }
                && reloaded.Regions[0] is { Id: "spawn", Shape: PointRegionShapeDef },
                "saved map round-trips the edited regions");
            Check(
                reloaded.Variables.Count == 1 && reloaded.Variables[0].Id == "flag"
                && reloaded.Variables[0].InitialValue.Type == TriggerVariableType.Bool
                && reloaded.Variables[0].InitialValue.BoolValue,
                "saved map round-trips the edited variables");
            var reloadedTrigger = reloaded.Triggers.SingleOrDefault();
            Check(
                reloadedTrigger is { Id: "start", Mode: TriggerMode.Once, Enabled: true }
                && reloadedTrigger.Events.Count == 3
                && reloadedTrigger.Events[0] is MapStartEventDef
                && reloadedTrigger.Events[1] is EnterEventDef { Region: "zone" }
                && reloadedTrigger.Events[2] is NeverEventDef
                && reloadedTrigger.Conditions.Count == 2
                && reloadedTrigger.Conditions[0] is VariableCompareConditionDef { Variable: "flag" }
                && reloadedTrigger.Conditions[1] is TestCounterConditionDef { Threshold: 7, Label: "custom", Flag: true }
                && reloadedTrigger.Actions.Count == 3
                && reloadedTrigger.Actions[0] is SpawnUnitActionDef { Entity: "testUnit", At: "spawn" }
                && reloadedTrigger.Actions[1] is SetVariableActionDef { Variable: "flag", Value.BoolValue: true }
                && reloadedTrigger.Actions[2] is TestCounterActionDef { Amount: 9, Message: "hello" },
                "saved map round-trips the edited trigger");

            await viewModel.CloseMapCommand.ExecuteAsync(null);
            await SettleAsync();
            Check(viewModel.IsStartPageOpen, "Close map returns to the start page");
            File.Delete(draft);

            await RunUnsavedChecksAsync(viewModel, outputDirectory);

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

    private static async Task RunUnsavedChecksAsync(MainViewModel mainViewModel, string outputDirectory)
    {
        // Render the dialog once (in Chinese, at the largest scale) so its layout can be reviewed.
        mainViewModel.SetLanguageCommand.Execute("zh-Hans");
        await SettleAsync();
        var dialog = new UnsavedChangesDialog("testMap.toml", 1.25);
        dialog.Show();
        await SettleAsync();
        Check(
            dialog.FindControl<TextBlock>("HeadingText")?.Text
                == LocalizationService.Format("Dialog.UnsavedHeading", "testMap.toml"),
            "unsaved dialog heading names the map");
        Check(
            dialog.FindControl<LayoutTransformControl>("ScaleHost")?.LayoutTransform is ScaleTransform { ScaleX: 1.25 },
            "unsaved dialog follows the interface scale");
        Render(dialog, Path.Combine(outputDirectory, "ui-unsaved-dialog.png"));
        dialog.Close();
        mainViewModel.SetLanguageCommand.Execute("en");
        await SettleAsync();

        var prompt = new ScriptedPrompt();
        var picker = new ScriptedFilePicker();
        var standalone = new MainViewModel(picker, new AppSettings(), prompt);

        await standalone.NewMapCommand.ExecuteAsync(null);
        Check(standalone.IsEditorOpen, "unsaved check: new map opens");
        standalone.Editor!.ReportEdited();
        Check(standalone.HasUnsavedChanges, "editing marks the map dirty");

        prompt.Choices.Enqueue(UnsavedChangesChoice.Cancel);
        await standalone.CloseMapCommand.ExecuteAsync(null);
        Check(
            standalone.IsEditorOpen && prompt.Calls == 1,
            "Cancel keeps the map open");

        prompt.Choices.Enqueue(UnsavedChangesChoice.Discard);
        await standalone.CloseMapCommand.ExecuteAsync(null);
        Check(standalone.IsStartPageOpen, "Don't save closes the map without writing it");

        // A dirty map is protected from New map and from Open map.
        await standalone.NewMapCommand.ExecuteAsync(null);
        var firstEditor = standalone.Editor!;
        firstEditor.ReportEdited();
        prompt.Choices.Enqueue(UnsavedChangesChoice.Cancel);
        await standalone.NewMapCommand.ExecuteAsync(null);
        Check(ReferenceEquals(standalone.Editor, firstEditor), "New map respects Cancel");

        picker.NextSavePath = null;
        prompt.Choices.Enqueue(UnsavedChangesChoice.Save);
        await standalone.CloseMapCommand.ExecuteAsync(null);
        Check(
            standalone.IsEditorOpen && standalone.Editor!.IsDirty,
            "a cancelled Save As keeps the dirty map open");
        Check(
            standalone.StatusMessage == LocalizationService.Get("Status.SaveCancelled"),
            $"a cancelled Save As says so in the status bar (actual {standalone.StatusMessage})");

        var savedPath = Path.Combine(outputDirectory, "ui-unsaved-save.toml");
        File.Delete(savedPath);
        picker.NextSavePath = savedPath;
        prompt.Choices.Enqueue(UnsavedChangesChoice.Save);
        await standalone.CloseMapCommand.ExecuteAsync(null);
        Check(
            File.Exists(savedPath) && standalone.IsStartPageOpen,
            "Save writes the map before closing it");
        File.Delete(savedPath);

        if (FindSampleMap() is { } sample)
        {
            await standalone.NewMapCommand.ExecuteAsync(null);
            standalone.Editor!.ReportEdited();
            picker.OpenCalls = 0;
            picker.NextOpenPath = sample;
            prompt.Choices.Enqueue(UnsavedChangesChoice.Cancel);
            await standalone.OpenMapCommand.ExecuteAsync(null);
            Check(
                picker.OpenCalls == 0 && standalone.Editor!.Document.Width == 32,
                "Open map asks before replacing a dirty map");

            prompt.Choices.Enqueue(UnsavedChangesChoice.Discard);
            await standalone.OpenMapCommand.ExecuteAsync(null);
            Check(
                picker.OpenCalls == 1 && standalone.Editor!.Document.Width == 64,
                "Don't save lets Open map replace the dirty map");
        }

        // Closing the window follows the same confirmation path.
        var windowPrompt = new ScriptedPrompt();
        var windowViewModel = new MainViewModel(new ScriptedFilePicker(), new AppSettings(), windowPrompt);
        await windowViewModel.NewMapCommand.ExecuteAsync(null);
        windowViewModel.Editor!.ReportEdited();
        var extraWindow = new MainWindow
        {
            DataContext = windowViewModel,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Position = new PixelPoint(-4000, -4000),
        };
        extraWindow.Show();
        await SettleAsync();

        windowPrompt.Choices.Enqueue(UnsavedChangesChoice.Cancel);
        extraWindow.Close();
        await SettleAsync();
        Check(extraWindow.IsVisible, "closing a dirty window with Cancel keeps it open");

        windowPrompt.Choices.Enqueue(UnsavedChangesChoice.Discard);
        extraWindow.Close();
        await SettleAsync();
        Check(!extraWindow.IsVisible, "closing a dirty window with Don't save closes it");
    }

    private sealed class ScriptedPrompt : IUnsavedChangesPrompt
    {
        public Queue<UnsavedChangesChoice> Choices { get; } = new();

        public int Calls { get; private set; }

        public Task<UnsavedChangesChoice> AskAsync(string documentName, double uiScale = 1)
        {
            Calls++;
            return Task.FromResult(Choices.Count > 0 ? Choices.Dequeue() : UnsavedChangesChoice.Cancel);
        }
    }

    private sealed class ScriptedFilePicker : IMapFilePicker
    {
        public int OpenCalls { get; set; }

        public string? NextOpenPath { get; set; }

        public string? NextSavePath { get; set; }

        public Task<string?> PickMapToOpenAsync()
        {
            OpenCalls++;
            return Task.FromResult(NextOpenPath);
        }

        public Task<string?> PickMapToSaveAsync(string suggestedName) => Task.FromResult(NextSavePath);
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

/// <summary>Stand-in for a mod-defined trigger condition used by the smoke test.</summary>
public sealed class TestCounterConditionDef : TriggerConditionDef
{
    public int Threshold { get; set; }

    public string Label { get; set; } = string.Empty;

    public bool Flag { get; set; }
}

/// <summary>Stand-in for a mod-defined trigger action used by the smoke test.</summary>
public sealed class TestCounterActionDef : TriggerActionDef
{
    public int Amount { get; set; }

    public string Message { get; set; } = string.Empty;
}
