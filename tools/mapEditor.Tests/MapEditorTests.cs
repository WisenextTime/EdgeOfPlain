using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Content.Base.Triggers.Conditions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;
using EdgeOfPlain.MapEditor.ViewModels;
using FixedMathSharp;
using Xunit;
// ReSharper disable All

[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace EdgeOfPlain.MapEditor.Tests;

public sealed class MapEditorTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly EditorSession _session;
    private readonly string _previousSettingsPath;

    public MapEditorTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "EdgeOfPlain.MapEditorTests", Guid.NewGuid().ToString("N"));
        _previousSettingsPath = AppSettings.FilePath;
        AppSettings.FilePath = Path.Combine(_tempRoot, "settings.json");
        var dataDir = Path.Combine(_tempRoot, "data");
        var modDir = Path.Combine(_tempRoot, "mods");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(modDir);
        _session = EditorSession.Create(dataDir, modDir, loadModPackages: false);
    }

    public void Dispose()
    {
        AppSettings.FilePath = _previousSettingsPath;
        _session.Dispose();
        try
        {
            if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Best effort cleanup for temp test directories.
        }
    }

    private static int CountTiles(MapDocument document, ushort gid)
    {
        var total = 0;
        for (var y = 0; y < document.Height; y++)
        for (var x = 0; x < document.Width; x++)
        {
            if (document.Get(x, y) == gid) total++;
        }

        return total;
    }

    private static void Apply(MapDocument document, IEnumerable<IntPoint> tiles, ushort gid)
    {
        foreach (var tile in tiles) document.Set(tile.X, tile.Y, gid);
    }

    private static int CountSubstring(string text, string value)
    {
        var total = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal);
             index >= 0;
             index = text.IndexOf(value, index + 1, StringComparison.Ordinal))
        {
            total++;
        }

        return total;
    }

    [Fact]
    public void TileGeometryAndFloodFillWorkAsExpected()
    {
        var document = MapDocument.CreateEmpty(16, 8);

        document.Set(1, 1, 1);
        Assert.Equal(1, CountTiles(document, 1));

        Apply(document, TileGeometry.Shape(new IntPoint(0, 0), new IntPoint(3, 3), MapTool.Line, false), 2);
        Assert.Equal(4, CountTiles(document, 2));

        Apply(document, TileGeometry.Shape(new IntPoint(5, 1), new IntPoint(8, 4), MapTool.Rectangle, false), 3);
        Assert.Equal(12, CountTiles(document, 3));

        Apply(document, TileGeometry.Shape(new IntPoint(10, 1), new IntPoint(12, 3), MapTool.Rectangle, true), 4);
        Assert.Equal(9, CountTiles(document, 4));

        Apply(document, TileGeometry.Shape(new IntPoint(15, 7), new IntPoint(15, 7), MapTool.Rectangle, false), 5);
        Assert.Equal(1, CountTiles(document, 5));

        var empties = CountTiles(document, 0);
        Assert.True(document.FloodFill(0, 7, 6));
        Assert.Equal(empties - 4, CountTiles(document, 6));
        Assert.Equal(0, document.Get(6, 2) + document.Get(7, 2) + document.Get(6, 3) + document.Get(7, 3));

        Assert.False(document.FloodFill(0, 7, 6));

        document.Set(0, 0, 0);
        Assert.Equal(5, CountTiles(document, 0));
    }

    [Fact]
    public void RepositoryTestMapRoundTrips()
    {
        var root = MapFileService.LocateRepositoryContentRoot();
        Assert.NotNull(root);
        var path = Path.Combine(root, "Map", "testMap.json");
        Assert.True(File.Exists(path));

        var document = MapFileService.Load(_session, path, loadTextures: false);
        var tempPath = Path.Combine(Path.GetTempPath(), $"eop-roundtrip-{Guid.NewGuid():N}.json");
        try
        {
            MapFileService.Save(_session, document, tempPath);
            var reloaded = MapFileService.Load(_session, tempPath, loadTextures: false);

            Assert.Equal(document.Width, reloaded.Width);
            Assert.Equal(document.Height, reloaded.Height);
            for (var y = 0; y < document.Height; y++)
            for (var x = 0; x < document.Width; x++)
            {
                Assert.Equal(document.Tiles[x, y], reloaded.Tiles[x, y]);
            }
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void UnknownTopLevelFieldsSurviveSaveAndReload()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, $"test-preserve-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "map.json");
            var copy = Path.Combine(folder, "copy.json");

            var document = MapDocument.CreateEmpty(4, 4);
            document.Tilesets.Add(new TilesetDocument { Id = "testTile", FirstGid = 1 });
            MapFileService.Save(_session, document, path);

            var rootNode = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            rootNode["markers"] = System.Text.Json.Nodes.JsonNode.Parse("""
                [
                	{ "name": "spawn", "position": [1, 2] },
                	{ "name": "goal", "radius": 3 }
                ]
                """);
            rootNode["triggerSettings"] = System.Text.Json.Nodes.JsonNode.Parse("""
                { "mode": "instant" }
                """);
            File.WriteAllText(path, rootNode.ToJsonString(_session.Content.Schema.IndentedOptions));

            var loaded = MapFileService.Load(_session, path, loadTextures: false);
            Assert.Equal(4, loaded.Width);
            Assert.Equal(4, loaded.Height);
            Assert.NotNull(loaded.SourceDocument);
            Assert.Equal(7, loaded.SourceDocument.Count);

            loaded.Set(2, 1, 7);
            MapFileService.Save(_session, loaded, path);
            var saved = File.ReadAllText(path);

            var savedObj = System.Text.Json.Nodes.JsonNode.Parse(saved)!.AsObject();
            Assert.Equal(2, savedObj["markers"]!.AsArray().Count);
            Assert.Contains("\"name\": \"spawn\"", saved);
            Assert.Contains("\"position\":", saved);
            Assert.Contains("\"radius\": 3", saved);
            Assert.Contains("\"triggerSettings\":", saved);
            Assert.Contains("\"mode\": \"instant\"", saved);
            Assert.Equal(1, CountSubstring(saved, "\"tiles\":"));
            Assert.Equal(1, CountSubstring(saved, "\"width\":"));
            Assert.Equal(1, CountSubstring(saved, "\"height\":"));
            Assert.Equal(1, CountSubstring(saved, "\"tilesets\":"));
            Assert.Contains("\"tileSet\": \"testTile\"", saved);

            var reloaded = MapFileService.Load(_session, path, loadTextures: false);
            Assert.Equal(7, reloaded.Get(2, 1));
            Assert.NotNull(reloaded.SourceDocument);
            Assert.Equal(7, reloaded.SourceDocument.Count);

            MapFileService.Save(_session, reloaded, copy);
            var savedCopy = File.ReadAllText(copy);
            var savedCopyObj = System.Text.Json.Nodes.JsonNode.Parse(savedCopy)!.AsObject();
            Assert.Equal(2, savedCopyObj["markers"]!.AsArray().Count);
            Assert.Contains("\"triggerSettings\":", savedCopy);

            var freshPath = Path.Combine(folder, "fresh.json");
            MapFileService.Save(_session, MapDocument.CreateEmpty(4, 4), freshPath);
            Assert.DoesNotContain("markers", File.ReadAllText(freshPath));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TriggerLayerRoundTripsThroughJson()
    {
        static Vector2d P(int x, int y) => new((Fixed64)x, (Fixed64)y);

        var folder = Path.Combine(AppContext.BaseDirectory, $"test-triggers-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "triggerMap.json");

            var document = MapDocument.CreateEmpty(6, 6);
            document.Variables.Add(new VariableDef { Id = "flag", InitialValue = TriggerValue.FromBool(false) });
            document.Variables.Add(new VariableDef { Id = "score", InitialValue = TriggerValue.FromInt(3) });
            document.Regions.Add(new RegionDef { Id = "spawn", Shape = new PointRegionShapeDef { Position = P(64, 64) } });
            document.Regions.Add(new RegionDef { Id = "area", Shape = new RectRegionShapeDef { Position = P(0, 0), Size = P(128, 128) } });
            document.Regions.Add(new RegionDef { Id = "circle", Shape = new CircleRegionShapeDef { Position = P(160, 160), Radius = (Fixed64)48 } });
            document.Triggers.Add(new TriggerDef
            {
                Id = "start",
                Enabled = true,
                Mode = TriggerMode.Once,
                Events = [new MapStartEventDef()],
                Conditions =
                [
                    new VariableCompareConditionDef
                    {
                        Variable = "score",
                        Operator = TriggerComparison.GreaterOrEqual,
                        Value = TriggerValue.FromInt(1),
                    },
                ],
                Actions =
                [
                    new SpawnUnitActionDef { Entity = "testUnit", At = "spawn", Owner = 0, Rotation = (Fixed64)90 },
                    new SetVariableActionDef { Variable = "flag", Value = TriggerValue.FromBool(true) },
                    new CallTriggerActionDef { Trigger = "next" },
                ],
            });
            document.Triggers.Add(new TriggerDef { Id = "next", Events = [new NeverEventDef()] });

            MapFileService.Save(_session, document, path);
            var saved = File.ReadAllText(path);

            Assert.Contains("\"regions\":", saved);
            Assert.Contains("\"type\": \"point\"", saved);
            Assert.Contains("\"type\": \"rect\"", saved);
            Assert.Contains("\"type\": \"circle\"", saved);
            Assert.Contains("\"triggers\":", saved);
            Assert.Contains("\"type\": \"mapStart\"", saved);
            Assert.Contains("\"type\": \"never\"", saved);
            Assert.Contains("\"type\": \"variableCompare\"", saved);
            Assert.Contains("\"type\": \"spawnUnit\"", saved);
            Assert.Contains("\"type\": \"setVariable\"", saved);
            Assert.Contains("\"type\": \"callTrigger\"", saved);
            Assert.Contains("\"operator\": \">=\"", saved);
            Assert.Contains("\"mode\": \"once\"", saved);
            Assert.Contains("\"position\":", saved);
            Assert.Contains("\"radius\": 48", saved);

            var reloaded = MapFileService.Load(_session, path, loadTextures: false);
            Assert.Equal(2, reloaded.Variables.Count);
            Assert.False(reloaded.Variables[0].InitialValue.AsBool);
            Assert.Equal(3, reloaded.Variables[1].InitialValue.AsInt);
            Assert.Equal(3, reloaded.Regions.Count);
            Assert.IsType<PointRegionShapeDef>(reloaded.Regions[0].Shape);
            Assert.IsType<RectRegionShapeDef>(reloaded.Regions[1].Shape);
            Assert.IsType<CircleRegionShapeDef>(reloaded.Regions[2].Shape);

            var trigger = reloaded.Triggers.Single(item => item.Id == "start");
            Assert.True(trigger.Enabled);
            Assert.Equal(TriggerMode.Once, trigger.Mode);
            Assert.Single(trigger.Events);
            Assert.IsType<MapStartEventDef>(trigger.Events[0]);
            var compare = Assert.IsType<VariableCompareConditionDef>(Assert.Single(trigger.Conditions));
            Assert.Equal("score", compare.Variable);
            Assert.Equal(TriggerComparison.GreaterOrEqual, compare.Operator);
            Assert.Equal(1, compare.Value.AsInt);
            Assert.Equal(3, trigger.Actions.Count);
            var spawn = Assert.IsType<SpawnUnitActionDef>(trigger.Actions[0]);
            Assert.Equal("testUnit", spawn.Entity);
            Assert.Equal("spawn", spawn.At);
            Assert.True(Math.Abs((double)spawn.Rotation - 90) < 0.001);
            var set = Assert.IsType<SetVariableActionDef>(trigger.Actions[1]);
            Assert.Equal("flag", set.Variable);
            Assert.True(set.Value.AsBool);
            var call = Assert.IsType<CallTriggerActionDef>(trigger.Actions[2]);
            Assert.Equal("next", call.Trigger);

            reloaded.Regions.Clear();
            reloaded.Variables.Clear();
            reloaded.Triggers.Clear();
            MapFileService.Save(_session, reloaded, path);
            var cleared = File.ReadAllText(path);
            Assert.DoesNotContain("regions", cleared);
            Assert.DoesNotContain("triggers", cleared);
            Assert.DoesNotContain("variables", cleared);
            Assert.Contains("\"tiles\": ", cleared);
            Assert.Contains("\"width\": 6", cleared);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ReferenceMetadataProducesPickersAndPropagatesRenames()
    {
        static bool HasReference(Type type, string propertyName, MapReferenceKind? expected)
        {
            var attribute = type.GetProperty(propertyName)?.GetCustomAttribute<MapReferenceAttribute>();
            return expected is null ? attribute is null : attribute?.Kind == expected;
        }

        Assert.True(HasReference(typeof(EnterEventDef), nameof(EnterEventDef.Region), MapReferenceKind.Region));
        Assert.True(HasReference(typeof(ExitEventDef), nameof(ExitEventDef.Region), MapReferenceKind.Region));
        Assert.True(HasReference(typeof(SpawnUnitActionDef), nameof(SpawnUnitActionDef.Entity), MapReferenceKind.Entity));
        Assert.True(HasReference(typeof(SpawnUnitActionDef), nameof(SpawnUnitActionDef.At), MapReferenceKind.PointRegion));
        Assert.True(HasReference(typeof(PlayerSpawnPointActionDef), nameof(PlayerSpawnPointActionDef.At), MapReferenceKind.PointRegion));
        Assert.True(HasReference(typeof(CallTriggerActionDef), nameof(CallTriggerActionDef.Trigger), MapReferenceKind.Trigger));
        Assert.True(HasReference(typeof(SetVariableActionDef), nameof(SetVariableActionDef.Variable), MapReferenceKind.Variable));
        Assert.True(HasReference(typeof(VariableCompareConditionDef), nameof(VariableCompareConditionDef.Variable), MapReferenceKind.Variable));

        var options = new Dictionary<MapReferenceKind, IReadOnlyList<string>>
        {
            [MapReferenceKind.Entity] = ["testUnit", "otherUnit"],
            [MapReferenceKind.PointRegion] = ["spawn"],
            [MapReferenceKind.Region] = ["spawn", "zone"],
            [MapReferenceKind.Trigger] = ["next"],
            [MapReferenceKind.Variable] = ["flag", "score"],
        };
        var spawn = new SpawnUnitActionDef();
        var properties = DefPropertyViewModel.ForTarget(spawn, () => { }, kind => options[kind]);
        var entity = properties.Single(property => property.Name == "Entity");
        var at = properties.Single(property => property.Name == "At");

        Assert.True(entity.IsReference);
        Assert.Equal(MapReferenceKind.Entity, entity.ReferenceKind);
        Assert.Contains("testUnit", entity.ReferenceOptions);
        Assert.DoesNotContain("spawn", entity.ReferenceOptions);

        Assert.True(at.IsReference);
        Assert.Equal(MapReferenceKind.PointRegion, at.ReferenceKind);
        Assert.Contains("spawn", at.ReferenceOptions);
        Assert.DoesNotContain("zone", at.ReferenceOptions);
        Assert.Equal(string.Empty, entity.ReferenceOptions[0]);

        entity.ReferenceValue = "testUnit";
        at.ReferenceValue = "spawn";
        Assert.Equal("testUnit", spawn.Entity);
        Assert.Equal("spawn", spawn.At);

        at.RenameReference(MapReferenceKind.PointRegion, "spawn", "spawn2");
        Assert.Equal("spawn2", spawn.At);
        Assert.Equal("spawn2", at.ReferenceValue);

        var setVariable = new SetVariableActionDef { Variable = "flag" };
        var variableProps = DefPropertyViewModel.ForTarget(setVariable, () => { }, kind => options[kind]);
        var variableProp = variableProps.Single(property => property.Name == "Variable");
        Assert.True(variableProp.IsReference);
        Assert.Equal(MapReferenceKind.Variable, variableProp.ReferenceKind);
        Assert.Contains("flag", variableProp.ReferenceOptions);
        Assert.Contains("score", variableProp.ReferenceOptions);
        variableProp.RenameReference(MapReferenceKind.Variable, "flag", "flag2");
        Assert.Equal("flag2", setVariable.Variable);
        Assert.Equal("flag2", variableProp.ReferenceValue);
    }

    [Fact]
    public void UnknownTriggerTypesAndFieldsArePreservedAcrossSaves()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, $"test-trigger-compat-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "map.json");
            var copy = Path.Combine(folder, "copy.json");
            MapFileService.Save(_session, MapDocument.CreateEmpty(4, 4), path);

            var rootObj = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            rootObj["regions"] = System.Text.Json.Nodes.JsonNode.Parse("""
                [
                	{
                		"id": "spawn",
                		"futureRegion": "region-extra",
                		"shape": {
                			"type": "point",
                			"position": [16, 32],
                			"futureShape": "shape-extra"
                		}
                	}
                ]
                """);
            rootObj["variables"] = System.Text.Json.Nodes.JsonNode.Parse("""
                [
                	{
                		"id": "flag",
                		"initialValue": true,
                		"futureVariable": "variable-extra"
                	}
                ]
                """);
            rootObj["triggers"] = System.Text.Json.Nodes.JsonNode.Parse("""
                [
                	{
                		"id": "known",
                		"futureTrigger": "trigger-extra",
                		"events": [
                			{ "type": "mapStart", "futureEvent": "event-extra" }
                		],
                		"conditions": [
                			{ "type": "variableCompare", "variable": "flag", "operator": "==", "value": true, "futureCondition": "condition-extra" },
                			{ "type": "futureCondition", "mixedConditionData": 7 }
                		],
                		"actions": [
                			{ "type": "setVariable", "variable": "flag", "value": true, "futureAction": "action-extra" },
                			{ "type": "futureAction", "mixedActionData": 8 }
                		]
                	},
                	{
                		"id": "future",
                		"events": [ { "type": "futureEvent", "futureEventData": 1 } ],
                		"conditions": [ { "type": "futureCondition", "futureConditionData": 2 } ],
                		"actions": [ { "type": "futureAction", "futureActionData": 3 } ]
                	}
                ]
                """);
            File.WriteAllText(path, rootObj.ToJsonString(_session.Content.Schema.IndentedOptions));

            var loaded = MapFileService.Load(_session, path, loadTextures: false);
            Assert.Equal(2, loaded.Triggers.Count);
            var future = loaded.Triggers.Single(trigger => trigger.Id == "future");
            Assert.Empty(future.Events);
            Assert.Empty(future.Conditions);
            Assert.Empty(future.Actions);
            var known = loaded.Triggers.Single(trigger => trigger.Id == "known");
            Assert.Single(known.Events);
            Assert.Single(known.Conditions);
            Assert.Single(known.Actions);
            Assert.Empty(TriggerValidator.Validate(_session, loaded));

            known.Mode = TriggerMode.Once;
            loaded.Variables[0].InitialValue = TriggerValue.FromBool(false);
            MapFileService.Save(_session, loaded, path);

            var saved = File.ReadAllText(path);
            var markers = new[]
            {
                "region-extra", "shape-extra", "variable-extra", "trigger-extra",
                "event-extra", "condition-extra", "action-extra",
                "futureEventData", "futureConditionData", "futureActionData",
                "mixedConditionData", "mixedActionData",
            };
            Assert.All(markers, marker => Assert.Equal(1, CountSubstring(saved, marker)));
            Assert.Contains("\"type\": \"futureEvent\"", saved);
            Assert.Contains("\"type\": \"futureCondition\"", saved);
            Assert.Contains("\"type\": \"futureAction\"", saved);
            Assert.Contains("\"mode\": \"once\"", saved);

            var reloaded = MapFileService.Load(_session, path, loadTextures: false);
            var futureReloaded = reloaded.Triggers.Single(trigger => trigger.Id == "future");
            Assert.Empty(futureReloaded.Events);
            Assert.Empty(futureReloaded.Conditions);
            Assert.Empty(futureReloaded.Actions);
            Assert.Empty(TriggerValidator.Validate(_session, reloaded));

            MapFileService.Save(_session, reloaded, copy);
            var copyText = File.ReadAllText(copy);
            Assert.All(markers, marker => Assert.Equal(1, CountSubstring(copyText, marker)));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task SaveFailureDoesNotCrashAndReportsStatusFailed()
    {
        var folder = Path.Combine(_tempRoot, "save-readonly");
        var path = Path.Combine(folder, "map.json");
        try
        {
            Directory.CreateDirectory(folder);
            MapFileService.Save(_session, MapDocument.CreateEmpty(4, 4), path);
            File.SetAttributes(path, FileAttributes.ReadOnly);

            var main = new MainViewModel(_session, new NullMapFilePicker(), new AppSettings());
            await main.OpenPathAsync(path);
            Assert.NotNull(main.Editor);
            main.Editor.ReportEdited();

            var failedEvents = new List<Exception>();
            main.Editor.SaveFailed += (_, ex) => failedEvents.Add(ex);

            await main.SaveCommand.ExecuteAsync(null);
            Assert.True(main.Editor.IsDirty);
            var error = Assert.IsType<UnauthorizedAccessException>(main.Editor.LastSaveError);
            Assert.Single(failedEvents, error);
            Assert.Equal(LocalizationService.Format("Status.SaveFailed", error.Message), main.StatusMessage);

            await main.Editor.SaveCommand.ExecuteAsync(null);
            Assert.True(main.Editor.IsDirty);
            var secondError = Assert.IsType<UnauthorizedAccessException>(main.Editor.LastSaveError);
            Assert.Equal(2, failedEvents.Count);
            Assert.Equal(LocalizationService.Format("Status.SaveFailed", secondError.Message), main.StatusMessage);
        }
        finally
        {
            if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void SaveOverwritesHiddenFileWithoutUnauthorizedAccess()
    {
        var folder = Path.Combine(_tempRoot, "save-hidden");
        var path = Path.Combine(folder, "map.json");
        try
        {
            Directory.CreateDirectory(folder);
            MapFileService.Save(_session, MapDocument.CreateEmpty(4, 4), path);
            File.SetAttributes(path, FileAttributes.Hidden);

            var updated = MapDocument.CreateEmpty(6, 5);
            MapFileService.Save(_session, updated, path);

            var bytes = File.ReadAllBytes(path);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
            var reloaded = MapFileService.Load(_session, path, loadTextures: false);
            Assert.Equal(6, reloaded.Width);
            Assert.Equal(5, reloaded.Height);
        }
        finally
        {
            if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void UndoRedoSupportsTileChangesFillClearAndResize()
    {
        var doc = MapDocument.CreateEmpty(4, 4);
        var editor = new MapEditorViewModel(_session, doc);

        editor.RecordTileBatch([new TileCellChange(1, 2, 0, 5)]);
        doc.Set(1, 2, 5);
        Assert.True(editor.CanUndo);
        Assert.False(editor.CanRedo);

        editor.SelectedGid = 3;
        editor.FillSelectedCommand.Execute(null);
        Assert.Equal((ushort)3, doc.Get(0, 0));
        Assert.Equal((ushort)3, doc.Get(1, 2));

        editor.ClearAllCommand.Execute(null);
        Assert.Equal((ushort)0, doc.Get(0, 0));

        Assert.True(editor.ResizeMap(6, 5));
        Assert.Equal(6, doc.Width);
        Assert.Equal(5, doc.Height);

        editor.UndoCommand.Execute(null);
        Assert.Equal(4, doc.Width);
        Assert.Equal(4, doc.Height);

        editor.UndoCommand.Execute(null);
        Assert.Equal((ushort)3, doc.Get(0, 0));

        editor.UndoCommand.Execute(null);
        Assert.Equal((ushort)5, doc.Get(1, 2));
        Assert.Equal((ushort)0, doc.Get(0, 0));

        editor.RedoCommand.Execute(null);
        Assert.Equal((ushort)3, doc.Get(0, 0));
        Assert.True(editor.CanRedo);
    }

    [Fact]
    public void AddAndRemoveTilesetUpdatesGidsAndClearsRemovedCells()
    {
        var doc = MapDocument.CreateEmpty(4, 4);
        var editor = new MapEditorViewModel(_session, doc);
        var available = editor.ListAvailableTilesets();
        Assert.NotEmpty(available);

        var id = available[0];
        Assert.True(editor.AddTileset(id, loadTextures: false));
        Assert.Single(doc.Tilesets);
        Assert.DoesNotContain(id, editor.ListAvailableTilesets());

        var added = doc.Tilesets[0];
        doc.Set(2, 1, added.Gid(0));
        Assert.True(editor.RemoveTileset(added));
        Assert.Empty(doc.Tilesets);
        Assert.Equal((ushort)0, doc.Get(2, 1));
        Assert.True(editor.CanUndo);
    }

    [Fact]
    public void ActionItemViewModelVariableSetterUpdatesDef()
    {
        var doc = MapDocument.CreateEmpty(4, 4);
        var varDef = new VariableDef { Id = "flag", InitialValue = TriggerValue.FromBool(false) };
        doc.Variables.Add(varDef);
        var actionDef = new SetVariableActionDef
        {
            Variable = "old",
            Value = TriggerValue.FromBool(true),
        };
        var triggerDef = new TriggerDef { Id = "t1", Actions = [actionDef] };
        doc.Triggers.Add(triggerDef);

        var editor = new MapEditorViewModel(_session, doc);
        var actionVm = editor.TriggerLayer.Triggers[0].Actions[0];
        actionVm.Variable = "flag";

        Assert.Equal("flag", actionDef.Variable);
        Assert.Equal("flag", actionVm.Variable);
    }

    [Fact]
    public void TilesetFileServiceRoundTripsAndDebugOverlayLoadsNewTileset()
    {
        var folder = Path.Combine(_tempRoot, "overlay-tileset");
        var dataDir = Path.Combine(folder, "data");
        var modDir = Path.Combine(folder, "mods");
        var contentDir = Path.Combine(folder, "content");
        var tilesetPath = Path.Combine(contentDir, "Contents", "Tilesets", "customTile.json");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(modDir);

        try
        {
            var def = new TilesetDef("customTile")
            {
                Width = 128,
                Height = 64,
                Texture = "Textures/Tiles/testTile#main",
                TileWidth = 32,
                TileHeight = 32,
                TileData =
                {
                    ["1"] = new TileData { Terrain = "water", Renderer = "randomTileColor", Random = [1, 2], Animation = [1, 3] },
                },
            };

            TilesetFileService.Save(def, tilesetPath);

            using var overlaySession = EditorSession.Create(dataDir, modDir, loadModPackages: false, contentOverrideDirectory: contentDir);
            var ids = TilesetLibrary.ListIds(overlaySession);
            Assert.Contains("customTile", ids);

            var loaded = TilesetFileService.LoadFromStore(overlaySession, "customTile");
            Assert.Equal("customTile", loaded.Id);
            Assert.Equal(128, loaded.Width);
            Assert.Equal(64, loaded.Height);
            Assert.Equal("water", loaded.TileData["1"].Terrain);
            Assert.Equal("randomTileColor", loaded.TileData["1"].Renderer);
            Assert.Equal([1, 2], loaded.TileData["1"].Random!);
            Assert.Equal([1, 3], loaded.TileData["1"].Animation!);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void MapPreviewExporterExtractsBuiltInAndCustomModSpawnPoints()
    {
        var doc = MapDocument.CreateEmpty(8, 8);
        doc.Regions.Add(new RegionDef
        {
            Id = "spawn_p1",
            Shape = new PointRegionShapeDef { Position = new Vector2d((Fixed64)64, (Fixed64)96) },
        });
        doc.Regions.Add(new RegionDef
        {
            Id = "spawn_p2",
            Shape = new PointRegionShapeDef { Position = new Vector2d((Fixed64)192, (Fixed64)160) },
        });
        doc.Triggers.Add(new TriggerDef
        {
            Id = "spawns",
            Actions =
            [
                new PlayerSpawnPointActionDef { At = "spawn_p1", Owner = 0 },
                new FakeModSpawnPointActionDef { At = "spawn_p2", Team = 2 },
            ],
        });

        var markers = MapPreviewExporter.ExtractSpawnPoints(doc);
        Assert.Equal(2, markers.Count);
        Assert.Equal(new SpawnPointMarker(0, 64, 96), markers[0]);
        Assert.Equal(new SpawnPointMarker(2, 192, 160), markers[1]);
    }

    [Fact]
    public void TilesetFileServiceRoundTripsAutoTilePaletteAndTransitions()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, $"test-autotile-ts-{Guid.NewGuid():N}");
        var dataDir = Path.Combine(folder, "data");
        var modDir = Path.Combine(folder, "mods");
        var contentDir = Path.Combine(folder, "content");
        var tilesetPath = Path.Combine(contentDir, "Contents", "Tilesets", "autoCustom.json");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(modDir);

        try
        {
            var def = new TilesetDef("autoCustom")
            {
                Width = 1024,
                Height = 128,
                Texture = "Textures/Tiles/terrain#main",
                PaletteTiles = [0, 64],
                TileData =
                {
                    ["0"] = new TileData { Terrain = "ground", Group = "rock" },
                    ["64"] = new TileData
                    {
                        Terrain = "cliff",
                        Group = "rockCliff",
                        AutoTile = new AutoTileDef
                        {
                            Mode = AutoTileMode.Blob47,
                            BaseTile = 64,
                            ConnectTo = ["rockCliff"],
                            ClampToEdge = false,
                            InteriorRandom = [110, 111],
                            TaperBaseTile = 112,
                            TaperOnGroups = ["rock"],
                            TaperRenderer = "terrainTile",
                        },
                    },
                },
                Transitions =
                [
                    new TileTransitionDef
                    {
                        SourceGroups = ["rockCliff"],
                        TargetGroups = ["rock"],
                        BaseTile = 64,
                        Priority = 60,
                        Renderer = "shoreOverlay",
                    },
                ],
            };

            TilesetFileService.Save(def, tilesetPath);

            using var overlaySession = EditorSession.Create(dataDir, modDir, loadModPackages: false, contentOverrideDirectory: contentDir);
            var loaded = TilesetFileService.LoadFromStore(overlaySession, "autoCustom");
            Assert.Equal([0, 64], loaded.PaletteTiles!);
            Assert.Equal("rock", loaded.TileData["0"].Group);
            var auto = loaded.TileData["64"].AutoTile;
            Assert.NotNull(auto);
            Assert.Equal(AutoTileMode.Blob47, auto.Mode);
            Assert.Equal(64, auto.BaseTile);
            Assert.Equal(["rockCliff"], auto.ConnectTo!);
            Assert.False(auto.ClampToEdge);
            Assert.Equal([110, 111], auto.InteriorRandom!);
            Assert.Equal(112, auto.TaperBaseTile);
            Assert.Equal(["rock"], auto.TaperOnGroups!);
            Assert.Equal("terrainTile", auto.TaperRenderer);
            Assert.Single(loaded.Transitions);
            Assert.Equal(["rockCliff"], loaded.Transitions[0].SourceGroups!);
            Assert.Equal(["rock"], loaded.Transitions[0].TargetGroups);
            Assert.Equal(60, loaded.Transitions[0].Priority);
            Assert.Equal("shoreOverlay", loaded.Transitions[0].Renderer);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TerrainShowcaseMapLoadsWithFilteredPalette()
    {
        var root = MapFileService.LocateRepositoryContentRoot();
        Assert.NotNull(root);
        var path = Path.Combine(root, "Map", "terrainShowcase.json");
        Assert.True(File.Exists(path));

        var document = MapFileService.Load(_session, path, loadTextures: false);
        Assert.Equal(64, document.Width);
        Assert.Equal(64, document.Height);

        var vm = new MapEditorViewModel(_session, document);
        Assert.Single(vm.Tilesets);
        Assert.Equal(18, vm.Tilesets[0].Tiles.Count);
    }

    [Fact]
    public void EllipseGeometryAndBrushFootprintWorkAsExpected()
    {
        // Single tile degenerate ellipse.
        var single = TileGeometry.Shape(new IntPoint(4, 4), new IntPoint(4, 4), MapTool.Ellipse, false).ToList();
        Assert.Equal([new IntPoint(4, 4)], single);

        // Thin strip (2 tiles tall) should fill cleanly without gaps.
        var strip = TileGeometry.Shape(new IntPoint(0, 0), new IntPoint(4, 1), MapTool.Ellipse, true).ToHashSet();
        Assert.Equal(10, strip.Count);

        // Filled vs outline on odd and even bounds: outline is strict subset of filled and symmetric.
        foreach (var end in new[] { new IntPoint(6, 4), new IntPoint(7, 5), new IntPoint(8, 8) })
        {
            var start = new IntPoint(0, 0);
            var filled = TileGeometry.Shape(start, end, MapTool.Ellipse, true).ToHashSet();
            var outline = TileGeometry.Shape(start, end, MapTool.Ellipse, false).ToHashSet();

            Assert.NotEmpty(filled);
            Assert.NotEmpty(outline);
            Assert.True(outline.IsSubsetOf(filled));
            Assert.True(outline.Count < filled.Count);

            foreach (var p in filled)
            {
                Assert.Contains(new IntPoint(end.X - p.X, p.Y), filled);
                Assert.Contains(new IntPoint(p.X, end.Y - p.Y), filled);
            }

            foreach (var p in outline)
            {
                var hasOutsideNeighbor =
                    !filled.Contains(new IntPoint(p.X - 1, p.Y))
                    || !filled.Contains(new IntPoint(p.X + 1, p.Y))
                    || !filled.Contains(new IntPoint(p.X, p.Y - 1))
                    || !filled.Contains(new IntPoint(p.X, p.Y + 1));
                Assert.True(hasOutsideNeighbor);
            }
        }

        // Brush footprints.
        Assert.Equal([new IntPoint(5, 5)], TileGeometry.BrushFootprint(new IntPoint(5, 5), 1).ToList());
        var b2 = TileGeometry.BrushFootprint(new IntPoint(5, 5), 2).ToHashSet();
        Assert.Equal(4, b2.Count);
        Assert.Contains(new IntPoint(4, 4), b2);
        Assert.Contains(new IntPoint(5, 5), b2);
        var b3 = TileGeometry.BrushFootprint(new IntPoint(5, 5), 3).ToHashSet();
        Assert.Equal(9, b3.Count);
        Assert.Contains(new IntPoint(4, 4), b3);
        Assert.Contains(new IntPoint(6, 6), b3);
        Assert.Equal(25, TileGeometry.BrushFootprint(new IntPoint(5, 5), 5).Count());
    }

    [Fact]
    public void UiScaleServiceClampsAndComputesScaledFonts()
    {
        Assert.Equal(UiScaleService.MinScale, UiScaleService.Clamp(0.2));
        Assert.Equal(UiScaleService.MaxScale, UiScaleService.Clamp(3.0));
        Assert.Equal(1.0, UiScaleService.Clamp(double.NaN));
        Assert.Equal(1.0, UiScaleService.Clamp(double.PositiveInfinity));
        Assert.Equal(1.25, UiScaleService.Clamp(1.25));

        Assert.Equal(10.0, UiScaleService.ScaledFontSize(12.5, 0.8));
        Assert.Equal(12.5, UiScaleService.ScaledFontSize(12.5, 1.0));
        Assert.Equal(18.75, UiScaleService.ScaledFontSize(12.5, 1.5));
        Assert.Equal(18.75, UiScaleService.ScaledFontSize(12.5, 5.0));
    }

    [Fact]
    public void ChunkSizeBrushSizeAndFillShapesBehaveAndPersist()
    {
        var doc = MapDocument.CreateEmpty(64, 64);
        var settings = new AppSettings();
        var main = new MainViewModel(_session, new NullMapFilePicker(), settings);
        main.Editor = new MapEditorViewModel(_session, doc)
        {
            ChunkSize = main.ChunkSize,
        };

        main.ApplySettings("en", 1.35, 13);
        Assert.Equal(13, main.ChunkSize);
        Assert.Equal(13, main.Editor.ChunkSize);
        Assert.Equal(1.35, main.UiScale, 3);
        Assert.Equal("en", LocalizationService.CurrentCode);

        // Out-of-range clamping.
        main.ApplySettings(null, 5.0, 1);
        Assert.Equal(2, main.ChunkSize);
        Assert.Equal(2, main.Editor.ChunkSize);
        Assert.Equal(UiScaleService.MaxScale, main.UiScale, 3);
        main.ApplySettings(null, 0.2, 999);
        Assert.Equal(256, main.ChunkSize);
        Assert.Equal(256, main.Editor.ChunkSize);
        Assert.Equal(UiScaleService.MinScale, main.UiScale, 3);

        main.ApplySettings("zh-Hans", 1.25, 40);
        var reloadedSettings = AppSettings.Load();
        Assert.Equal(40, reloadedSettings.ChunkSize);
        Assert.Equal(1.25, reloadedSettings.UiScale, 3);
        Assert.Equal("zh-Hans", reloadedSettings.Language);
        var main2 = new MainViewModel(_session, new NullMapFilePicker(), reloadedSettings);
        Assert.Equal(40, main2.ChunkSize);
        Assert.Equal(1.25, main2.UiScale, 3);

        // Brush size and FillShapes flags.
        Assert.True(main.Editor.IsBrushTool);
        Assert.False(main.Editor.IsShapeFillable);
        main.Editor.BrushSize = 20;
        Assert.Equal(9, main.Editor.BrushSize);
        main.Editor.BrushSize = 0;
        Assert.Equal(1, main.Editor.BrushSize);
        main.Editor.IncreaseBrushSizeCommand.Execute(null);
        Assert.Equal(2, main.Editor.BrushSize);
        Assert.Equal("2×2", main.Editor.BrushSizeText);
        main.Editor.ResetBrushSizeCommand.Execute(null);
        Assert.Equal(1, main.Editor.BrushSize);
        Assert.Equal("1×1", main.Editor.BrushSizeText);
        main.Editor.IncreaseBrushSizeCommand.Execute(null);
        main.Editor.DecreaseBrushSizeCommand.Execute(null);
        Assert.Equal(1, main.Editor.BrushSize);

        main.Editor.Tool = MapTool.Rectangle;
        Assert.False(main.Editor.IsBrushTool);
        Assert.True(main.Editor.IsShapeFillable);
        Assert.False(main.Editor.FillShapes);
        main.Editor.ToggleFillShapesCommand.Execute(null);
        Assert.True(main.Editor.FillShapes);

        main.Editor.Tool = MapTool.Ellipse;
        Assert.True(main.Editor.IsEllipse);
        Assert.True(main.Editor.IsShapeFillable);
    }

    [Fact]
    public async Task RecentMapsPersistAcrossSessionsAndCanBeCleared()
    {
        var mapPath = Path.Combine(_tempRoot, "recentTest.json");
        MapFileService.Save(_session, MapDocument.CreateEmpty(4, 4), mapPath);

        var main = new MainViewModel(_session, new NullMapFilePicker(), AppSettings.Load());
        await main.OpenPathAsync(mapPath);
        Assert.True(main.HasRecentMaps);
        Assert.Single(main.RecentMaps);

        var persisted = AppSettings.Load();
        Assert.Contains(Path.GetFullPath(mapPath), persisted.RecentMaps);

        var main2 = new MainViewModel(_session, new NullMapFilePicker(), persisted);
        Assert.True(main2.HasRecentMaps);
        Assert.Single(main2.RecentMaps);
        Assert.Equal(Path.GetFullPath(mapPath), main2.RecentMaps[0].FilePath);

        main2.ClearRecentMapsCommand.Execute(null);
        Assert.False(main2.HasRecentMaps);
        Assert.Empty(main2.RecentMaps);
        Assert.Empty(AppSettings.Load().RecentMaps);
    }

    [ContentTypeName("fakeModSpawnPoint")]
    private sealed class FakeModSpawnPointActionDef : TriggerActionDef
    {
        [MapReference(MapReferenceKind.PointRegion)]
        public string At { get; set; } = string.Empty;

        public int Team { get; set; }
    }

    private sealed class NullMapFilePicker : IMapFilePicker
    {
        public Task<string?> PickMapToOpenAsync() => Task.FromResult<string?>(null);

        public Task<string?> PickMapToSaveAsync(string suggestedName) => Task.FromResult<string?>(null);

        public Task<string?> PickPreviewToSaveAsync(string suggestedName, string? startDirectory = null) => Task.FromResult<string?>(null);

        public Task<string?> PickFolderAsync(string title, string? startDirectory = null) => Task.FromResult<string?>(null);

        public Task<string?> PickTilesetToOpenAsync(string? startDirectory = null) => Task.FromResult<string?>(null);

        public Task<string?> PickTilesetToSaveAsync(string suggestedName, string? startDirectory = null) => Task.FromResult<string?>(null);
    }
}
