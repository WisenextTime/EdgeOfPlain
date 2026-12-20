using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Content.Base.Triggers.Conditions;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;
using EdgeOfPlain.MapEditor.ViewModels;
using FixedMathSharp;
using Xunit;

[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace EdgeOfPlain.MapEditor.Tests;

public sealed class MapEditorTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly EditorSession _session;

    public MapEditorTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "EdgeOfPlain.MapEditorTests", Guid.NewGuid().ToString("N"));
        var dataDir = Path.Combine(_tempRoot, "data");
        var modDir = Path.Combine(_tempRoot, "mods");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(modDir);
        _session = EditorSession.Create(dataDir, modDir, loadModPackages: false);
    }

    public void Dispose()
    {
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
        var path = Path.Combine(root, "Map", "testMap.toml");
        Assert.True(File.Exists(path));

        var document = MapFileService.Load(_session, path, loadTextures: false);
        var tempPath = Path.Combine(Path.GetTempPath(), $"eop-roundtrip-{Guid.NewGuid():N}.toml");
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
            var path = Path.Combine(folder, "map.toml");
            var copy = Path.Combine(folder, "copy.toml");

            var document = MapDocument.CreateEmpty(4, 4);
            document.Tilesets.Add(new TilesetDocument { Id = "testTile", FirstGid = 1 });
            MapFileService.Save(_session, document, path);

            File.AppendAllText(path, """

                [[markers]]
                name = "spawn"
                position = [1, 2]

                [[markers]]
                name = "goal"
                radius = 3

                [triggerSettings]
                mode = "instant"
                """);

            var loaded = MapFileService.Load(_session, path, loadTextures: false);
            Assert.Equal(4, loaded.Width);
            Assert.Equal(4, loaded.Height);
            Assert.NotNull(loaded.SourceDocument);
            Assert.Equal(7, loaded.SourceDocument.Count);

            loaded.Set(2, 1, 7);
            MapFileService.Save(_session, loaded, path);
            var saved = File.ReadAllText(path);

            Assert.Equal(2, CountSubstring(saved, "[[markers]]"));
            Assert.Contains("name = \"spawn\"", saved);
            Assert.Contains("position = [1, 2]", saved);
            Assert.Contains("radius = 3", saved);
            Assert.Contains("[triggerSettings]", saved);
            Assert.Contains("mode = \"instant\"", saved);
            Assert.Equal(1, CountSubstring(saved, "tiles = "));
            Assert.Equal(1, CountSubstring(saved, "width = "));
            Assert.Equal(1, CountSubstring(saved, "height = "));
            Assert.Equal(1, CountSubstring(saved, "[[tilesets]]"));
            Assert.Contains("tileSet = \"testTile\"", saved);

            var reloaded = MapFileService.Load(_session, path, loadTextures: false);
            Assert.Equal(7, reloaded.Get(2, 1));
            Assert.NotNull(reloaded.SourceDocument);
            Assert.Equal(7, reloaded.SourceDocument.Count);

            MapFileService.Save(_session, reloaded, copy);
            var savedCopy = File.ReadAllText(copy);
            Assert.Equal(2, CountSubstring(savedCopy, "[[markers]]"));
            Assert.Contains("[triggerSettings]", savedCopy);

            var freshPath = Path.Combine(folder, "fresh.toml");
            MapFileService.Save(_session, MapDocument.CreateEmpty(4, 4), freshPath);
            Assert.DoesNotContain("markers", File.ReadAllText(freshPath));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TriggerLayerRoundTripsThroughToml()
    {
        static Vector2d P(int x, int y) => new((Fixed64)x, (Fixed64)y);

        var folder = Path.Combine(AppContext.BaseDirectory, $"test-triggers-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "triggerMap.toml");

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

            Assert.Contains("[[regions]]", saved);
            Assert.Contains("type = \"point\"", saved);
            Assert.Contains("type = \"rect\"", saved);
            Assert.Contains("type = \"circle\"", saved);
            Assert.Contains("[[triggers]]", saved);
            Assert.Contains("events = [{type = \"mapStart\"}]", saved);
            Assert.Contains("type = \"never\"", saved);
            Assert.Contains("type = \"variableCompare\"", saved);
            Assert.Contains("type = \"spawnUnit\"", saved);
            Assert.Contains("type = \"setVariable\"", saved);
            Assert.Contains("type = \"callTrigger\"", saved);
            Assert.Contains("operator = \">=\"", saved);
            Assert.Contains("mode = \"once\"", saved);
            Assert.Contains("position = [64, 64]", saved);
            Assert.Contains("radius = 48", saved);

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
            Assert.Contains("tiles = ", cleared);
            Assert.Contains("width = 6", cleared);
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
            var path = Path.Combine(folder, "map.toml");
            var copy = Path.Combine(folder, "copy.toml");
            MapFileService.Save(_session, MapDocument.CreateEmpty(4, 4), path);

            File.AppendAllText(path, """

                [[regions]]
                id = "spawn"
                futureRegion = "region-extra"
                [regions.shape]
                type = "point"
                position = [16, 32]
                futureShape = "shape-extra"

                [[variables]]
                id = "flag"
                initialValue = true
                futureVariable = "variable-extra"

                [[triggers]]
                id = "known"
                futureTrigger = "trigger-extra"
                [[triggers.events]]
                type = "mapStart"
                futureEvent = "event-extra"
                [[triggers.conditions]]
                type = "variableCompare"
                variable = "flag"
                operator = "=="
                value = true
                futureCondition = "condition-extra"
                [[triggers.conditions]]
                type = "futureCondition"
                mixedConditionData = 7
                [[triggers.actions]]
                type = "setVariable"
                variable = "flag"
                value = true
                futureAction = "action-extra"
                [[triggers.actions]]
                type = "futureAction"
                mixedActionData = 8

                [[triggers]]
                id = "future"
                [[triggers.events]]
                type = "futureEvent"
                futureEventData = 1
                [[triggers.conditions]]
                type = "futureCondition"
                futureConditionData = 2
                [[triggers.actions]]
                type = "futureAction"
                futureActionData = 3
                """);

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
            Assert.Contains("type = \"futureEvent\"", saved);
            Assert.Contains("type = \"futureCondition\"", saved);
            Assert.Contains("type = \"futureAction\"", saved);
            Assert.Contains("mode = \"once\"", saved);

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
}
