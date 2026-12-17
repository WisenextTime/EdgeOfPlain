using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EdgeOfPlain.Core.Content.Triggers.Actions;
using EdgeOfPlain.Core.Content.Triggers.Conditions;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.MapEditor.Controls;
using EdgeOfPlain.MapEditor.Models;
using EdgeOfPlain.MapEditor.Services;
using EdgeOfPlain.MapEditor.ViewModels;
using FixedMathSharp;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Headless smoke test for the map pipeline: <c>EdgeOfPlain.MapEditor --selftest &lt;map.toml&gt;</c>.
/// Loads a map, reports its contents, writes it to a temporary file and loads it again.
/// </summary>
public static class MapSelfTest
{
    public static int Run(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--tools", StringComparison.Ordinal))
        {
            return RunTools();
        }

        var path = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
            ? Path.GetFullPath(args[0])
            : DefaultMapPath();

        if (path is null || !File.Exists(path))
        {
            Console.WriteLine($"selftest: map not found ({path ?? "<no default map>"})");
            return 2;
        }

        Console.WriteLine($"map        : {path}");
        Console.WriteLine($"content    : {MapFileService.FindContentRoot(path) ?? "<none>"}");

        MapDocument document;
        try
        {
            document = MapFileService.Load(path, loadTextures: false);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"load failed: {exception.GetType().Name}: {exception.Message}");
            return 1;
        }

        Console.WriteLine($"size       : {document.Width} x {document.Height} (version {document.MapVersion})");

        foreach (var tileset in document.Tilesets)
        {
            Console.WriteLine(
                $"tileset    : {tileset.Id} firstGid={tileset.FirstGid} grid={tileset.Columns}x{tileset.Rows} " +
                $"tile={tileset.TileWidth}x{tileset.TileHeight} texture={Path.GetFileName(tileset.TexturePath)}");
        }

        var filled = 0;
        var distinct = new SortedSet<ushort>();
        for (var y = 0; y < document.Height; y++)
        for (var x = 0; x < document.Width; x++)
        {
            var gid = document.Tiles[x, y];
            if (gid == 0)
            {
                continue;
            }

            filled++;
            distinct.Add(gid);
        }

        Console.WriteLine($"filled     : {filled}/{document.Width * document.Height} tiles, gids: {string.Join(",", distinct)}");

        var tempPath = Path.Combine(Path.GetDirectoryName(path)!, ".selftest-roundtrip.toml");
        try
        {
            MapFileService.Save(document, tempPath);
            var reloaded = MapFileService.Load(tempPath, loadTextures: false);

            if (reloaded.Width != document.Width || reloaded.Height != document.Height)
            {
                Console.WriteLine($"round-trip: FAILED (size {reloaded.Width}x{reloaded.Height})");
                return 1;
            }

            for (var y = 0; y < document.Height; y++)
            for (var x = 0; x < document.Width; x++)
            {
                if (reloaded.Tiles[x, y] != document.Tiles[x, y])
                {
                    Console.WriteLine($"round-trip: FAILED at ({x},{y})");
                    return 1;
                }
            }

            Console.WriteLine($"round-trip : OK ({new FileInfo(tempPath).Length} bytes)");
            Console.WriteLine("--- saved file ---");
            foreach (var line in File.ReadLines(tempPath).Take(8))
            {
                Console.WriteLine(line.Length > 120 ? line[..120] + "…" : line);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        return 0;
    }

    private static string? DefaultMapPath()
    {
        var root = MapFileService.LocateRepositoryContentRoot();
        return root is null ? null : Path.Combine(root, "Map", "testMap.toml");
    }

    private static int RunTools()
    {
        var document = MapDocument.CreateEmpty(16, 8);
        var failures = 0;

        void Check(string name, int actual, int expected)
        {
            var ok = actual == expected;
            if (!ok)
            {
                failures++;
            }

            Console.WriteLine($"{(ok ? "PASS" : "FAIL"),-4} {name}: {actual} (expected {expected})");
        }

        int Count(ushort gid)
        {
            var total = 0;
            for (var y = 0; y < document.Height; y++)
            for (var x = 0; x < document.Width; x++)
            {
                if (document.Get(x, y) == gid)
                {
                    total++;
                }
            }

            return total;
        }

        void Apply(IEnumerable<IntPoint> tiles, ushort gid)
        {
            foreach (var tile in tiles)
            {
                document.Set(tile.X, tile.Y, gid);
            }
        }

        // Single tile paint.
        document.Set(1, 1, 1);
        Check("single tile", Count(1), 1);

        // Diagonal line, both ends included -> 4 tiles on 0..3.
        Apply(TileGeometry.Shape(new IntPoint(0, 0), new IntPoint(3, 3), MapTool.Line, false), 2);
        Check("diagonal line", Count(2), 4);

        // Rectangle outline 5,1 .. 8,4 -> perimeter of a 4x4 box = 12 tiles.
        Apply(TileGeometry.Shape(new IntPoint(5, 1), new IntPoint(8, 4), MapTool.Rectangle, false), 3);
        Check("rectangle outline", Count(3), 12);

        // Filled rectangle 10,1 .. 12,3 -> 3x3 = 9 tiles.
        Apply(TileGeometry.Shape(new IntPoint(10, 1), new IntPoint(12, 3), MapTool.Rectangle, true), 4);
        Check("filled rectangle", Count(4), 9);

        // A single-cell rectangle still paints exactly one tile.
        Apply(TileGeometry.Shape(new IntPoint(15, 7), new IntPoint(15, 7), MapTool.Rectangle, false), 5);
        Check("single cell rect", Count(5), 1);

        // The 4x4 outline at 5,1..8,4 leaves a closed 2x2 pocket at 6..7, 2..3 that the fill cannot reach:
        // the flood starts in the pit below the diagonal, so every other empty tile is filled.
        var empties = Count(0);
        var filled = document.FloodFill(0, 7, 6) ? Count(6) : 0;
        Check("flood fill", filled, empties - 4);
        Check("flood fill pocket", document.Get(6, 2) + document.Get(7, 2) + document.Get(6, 3) + document.Get(7, 3), 0);

        // Filling again with the same gid is a no-op.
        Check("flood fill no-op", document.FloodFill(0, 7, 6) ? 1 : 0, 0);

        // Erasing a painted tile restores it; only the untouchable pocket stays empty (4 + 1).
        document.Set(0, 0, 0);
        Check("erase", Count(0), 5);

        failures += RunUnknownFields();
        failures += RunTriggerLayer();
        failures += RunTriggerCompatibility();
        failures += RunReferenceMetadata();

        Console.WriteLine(failures == 0 ? "tools     : OK" : $"tools     : {failures} failure(s)");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// Loads a map that carries entries the editor knows nothing about, edits it and saves: the
    /// unknown entries must still be there, and the known ones must reflect the edit.
    /// </summary>
    private static int RunUnknownFields()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "selftest-preserve");
        var failures = 0;

        void Check(string name, bool ok)
        {
            if (!ok)
            {
                failures++;
            }

            Console.WriteLine($"{(ok ? "PASS" : "FAIL"),-4} {name}");
        }

        static int Count(string text, string value)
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

        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "map.toml");
            var copy = Path.Combine(folder, "copy.toml");

            var document = MapDocument.CreateEmpty(4, 4);
            document.Tilesets.Add(new TilesetDocument { Id = "testTile", FirstGid = 1 });
            MapFileService.Save(document, path);

            var extra = """

                [[markers]]
                name = "spawn"
                position = [1, 2]

                [[markers]]
                name = "goal"
                radius = 3

                [triggerSettings]
                mode = "instant"
                """;
            File.AppendAllText(path, extra);

            var loaded = MapFileService.Load(path, loadTextures: false);
            Check("unknown fields load", loaded.Width == 4 && loaded.Height == 4);
            Check("unknown fields kept in memory", loaded.SourceDocument is { Count: 7 });

            loaded.Set(2, 1, 7);
            MapFileService.Save(loaded, path);
            var saved = File.ReadAllText(path);

            Check("unknown table array saved", Count(saved, "[[markers]]") == 2);
            Check("unknown values saved", saved.Contains("name = \"spawn\"") &&
                                           saved.Contains("position = [1, 2]") &&
                                           saved.Contains("radius = 3"));
            Check("unknown table saved", saved.Contains("[triggerSettings]") &&
                                         saved.Contains("mode = \"instant\""));
            Check("known fields written once", Count(saved, "tiles = ") == 1 &&
                                               Count(saved, "width = ") == 1 &&
                                               Count(saved, "height = ") == 1 &&
                                               Count(saved, "[[tilesets]]") == 1);
            Check("unresolved tilesets kept", saved.Contains("tileSet = \"testTile\""));

            var reloaded = MapFileService.Load(path, loadTextures: false);
            Check("edit survives the save", reloaded.Get(2, 1) == 7);
            Check("unknown fields survive the reload", reloaded.SourceDocument is { Count: 7 });

            MapFileService.Save(reloaded, copy);
            var savedCopy = File.ReadAllText(copy);
            Check("save as keeps unknown fields", Count(savedCopy, "[[markers]]") == 2 &&
                                                   savedCopy.Contains("[triggerSettings]"));

            var fresh = MapDocument.CreateEmpty(4, 4);
            var freshPath = Path.Combine(folder, "fresh.toml");
            MapFileService.Save(fresh, freshPath);
            Check("new map has no foreign keys", !File.ReadAllText(freshPath).Contains("markers"));
        }
        catch (Exception exception)
        {
            failures++;
            Console.WriteLine($"FAIL unknown fields test: {exception.GetType().Name}: {exception.Message}");
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // Leftover scratch files are harmless.
            }
        }

        return failures;
    }

    /// <summary>
    /// Builds a map that carries the game's trigger layer and verifies the editor's TOML pipeline
    /// round-trips every part of it: regions of each shape, variables and all trigger parts.
    /// </summary>
    private static int RunTriggerLayer()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "selftest-triggers");
        var failures = 0;

        void Check(string name, bool ok)
        {
            if (!ok)
            {
                failures++;
            }

            Console.WriteLine($"{(ok ? "PASS" : "FAIL"),-4} {name}");
        }

        static Vector2d P(int x, int y) => new((Fixed64)x, (Fixed64)y);

        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "triggerMap.toml");

            var document = MapDocument.CreateEmpty(6, 6);
            document.Variables.Add(new VariableDef
            {
                Id = "flag",
                InitialValue = TriggerValue.FromBool(false),
            });
            document.Variables.Add(new VariableDef
            {
                Id = "score",
                InitialValue = TriggerValue.FromInt(3),
            });
            document.Regions.Add(new RegionDef
            {
                Id = "spawn",
                Shape = new PointRegionShapeDef { Position = P(64, 64) },
            });
            document.Regions.Add(new RegionDef
            {
                Id = "area",
                Shape = new RectRegionShapeDef { Position = P(0, 0), Size = P(128, 128) },
            });
            document.Regions.Add(new RegionDef
            {
                Id = "circle",
                Shape = new CircleRegionShapeDef { Position = P(160, 160), Radius = (Fixed64)48 },
            });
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
                    new SpawnUnitActionDef
                    {
                        Entity = "testUnit",
                        At = "spawn",
                        Owner = 0,
                        Rotation = (Fixed64)90,
                    },
                    new SetVariableActionDef { Variable = "flag", Value = TriggerValue.FromBool(true) },
                    new CallTriggerActionDef { Trigger = "next" },
                ],
            });
            document.Triggers.Add(new TriggerDef { Id = "next", Events = [new NeverEventDef()] });

            MapFileService.Save(document, path);
            var saved = File.ReadAllText(path);
            Check("trigger TOML has regions", saved.Contains("[[regions]]") && saved.Contains("type = \"point\"") &&
                                             saved.Contains("type = \"rect\"") && saved.Contains("type = \"circle\""));
            Check("trigger TOML has triggers",
                saved.Contains("[[triggers]]") &&
                saved.Contains("events = [{type = \"mapStart\"}]") &&
                saved.Contains("conditions = [{") &&
                saved.Contains("actions = [{"));
            Check("trigger TOML has polymorphic types", saved.Contains("type = \"mapStart\"") &&
                                                        saved.Contains("type = \"never\"") &&
                                                        saved.Contains("type = \"variableCompare\"") &&
                                                        saved.Contains("type = \"spawnUnit\"") &&
                                                        saved.Contains("type = \"setVariable\"") &&
                                                        saved.Contains("type = \"callTrigger\""));
            Check("trigger TOML keeps values", saved.Contains("operator = \">=\"") &&
                                               saved.Contains("mode = \"once\"") &&
                                               saved.Contains("position = [64, 64]") &&
                                               saved.Contains("radius = 48"));

            var reloaded = MapFileService.Load(path, loadTextures: false);
            Check("variables round-trip", reloaded.Variables.Count == 2 &&
                                          reloaded.Variables[0].InitialValue.AsBool == false &&
                                          reloaded.Variables[1].InitialValue.AsInt == 3);
            Check("regions round-trip", reloaded.Regions.Count == 3 &&
                                        reloaded.Regions[0].Shape is PointRegionShapeDef &&
                                        reloaded.Regions[1].Shape is RectRegionShapeDef &&
                                        reloaded.Regions[2].Shape is CircleRegionShapeDef);
            var trigger = reloaded.Triggers.Single(item => item.Id == "start");
            Check("trigger parts round-trip", trigger.Enabled &&
                                              trigger.Mode == TriggerMode.Once &&
                                              trigger.Events is [MapStartEventDef] &&
                                              trigger.Conditions is [VariableCompareConditionDef] &&
                                              trigger.Conditions[0] is VariableCompareConditionDef { Variable: "score" } compare &&
                                              compare.Operator == TriggerComparison.GreaterOrEqual &&
                                              compare.Value.AsInt == 1 &&
                                              trigger.Actions.Count == 3 &&
                                              trigger.Actions[0] is SpawnUnitActionDef { Entity: "testUnit", At: "spawn" } spawn &&
                                              Math.Abs((double)spawn.Rotation - 90) < 0.001 &&
                                              trigger.Actions[1] is SetVariableActionDef { Variable: "flag" } set &&
                                              set.Value.AsBool &&
                                              trigger.Actions[2] is CallTriggerActionDef { Trigger: "next" });

            // Clearing the trigger layer must remove its entries from a saved existing map.
            reloaded.Regions.Clear();
            reloaded.Variables.Clear();
            reloaded.Triggers.Clear();
            MapFileService.Save(reloaded, path);
            var cleared = File.ReadAllText(path);
            Check("cleared trigger layer removed", !cleared.Contains("regions") && !cleared.Contains("triggers") &&
                                                   !cleared.Contains("variables"));
            Check("cleared map still has tiles", cleared.Contains("tiles = ") && cleared.Contains("width = 6"));
        }
        catch (Exception exception)
        {
            failures++;
            Console.WriteLine($"FAIL trigger layer test: {exception.GetType().Name}: {exception.Message}");
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // Leftover scratch files are harmless.
            }
        }

        return failures;
    }

    private static int RunReferenceMetadata()
    {
        var failures = 0;

        void Check(string name, bool ok)
        {
            if (!ok)
            {
                failures++;
            }

            Console.WriteLine($"{(ok ? "PASS" : "FAIL"),-4} {name}");
        }

        static bool HasReference(Type type, string propertyName, MapReferenceKind? expected)
        {
            var attribute = type.GetProperty(propertyName)?.GetCustomAttribute<MapReferenceAttribute>();
            return expected is null ? attribute is null : attribute?.Kind == expected;
        }

        Check("enter event region is a map reference",
            HasReference(typeof(EnterEventDef), nameof(EnterEventDef.Region), MapReferenceKind.Region));
        Check("exit event region is a map reference",
            HasReference(typeof(ExitEventDef), nameof(ExitEventDef.Region), MapReferenceKind.Region));
        Check("spawn entity is a map reference",
            HasReference(typeof(SpawnUnitActionDef), nameof(SpawnUnitActionDef.Entity), MapReferenceKind.Entity));
        Check("spawn position is a point region reference",
            HasReference(typeof(SpawnUnitActionDef), nameof(SpawnUnitActionDef.At), MapReferenceKind.PointRegion));
        Check("call trigger target is a map reference",
            HasReference(typeof(CallTriggerActionDef), nameof(CallTriggerActionDef.Trigger), MapReferenceKind.Trigger));
        Check("plain string fields stay text fields",
            HasReference(typeof(SetVariableActionDef), nameof(SetVariableActionDef.Variable), null)
            && HasReference(typeof(VariableCompareConditionDef), nameof(VariableCompareConditionDef.Variable), null));

        var options = new Dictionary<MapReferenceKind, IReadOnlyList<string>>
        {
            [MapReferenceKind.Entity] = ["testUnit", "otherUnit"],
            [MapReferenceKind.PointRegion] = ["spawn"],
            [MapReferenceKind.Region] = ["spawn", "zone"],
            [MapReferenceKind.Trigger] = ["next"],
        };
        var spawn = new SpawnUnitActionDef();
        var properties = DefPropertyViewModel.ForTarget(spawn, () => { }, kind => options[kind]);
        var entity = properties.Single(property => property.Name == "Entity");
        var at = properties.Single(property => property.Name == "At");
        Check("entity property becomes a reference editor",
            entity.IsReference && entity.ReferenceKind == MapReferenceKind.Entity
            && entity.ReferenceOptions.Contains("testUnit") && !entity.ReferenceOptions.Contains("spawn"));
        Check("point region property only offers point regions",
            at.IsReference && at.ReferenceKind == MapReferenceKind.PointRegion
            && at.ReferenceOptions.Contains("spawn") && !at.ReferenceOptions.Contains("zone"));
        Check("reference editors start with an empty choice",
            entity.ReferenceOptions.Count > 0 && entity.ReferenceOptions[0] == string.Empty);

        entity.ReferenceValue = "testUnit";
        at.ReferenceValue = "spawn";
        Check("reference editors write back to the definition",
            spawn.Entity == "testUnit" && spawn.At == "spawn");
        at.RenameReference(MapReferenceKind.PointRegion, "spawn", "spawn2");
        Check("renaming a region updates matching references",
            spawn.At == "spawn2" && at.ReferenceValue == "spawn2");

        return failures;
    }

    private static int RunTriggerCompatibility()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "selftest-trigger-compat");
        var failures = 0;

        void Check(string name, bool ok)
        {
            if (!ok)
            {
                failures++;
            }

            Console.WriteLine($"{(ok ? "PASS" : "FAIL"),-4} {name}");
        }

        static int Count(string text, string value)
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

        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "map.toml");
            var copy = Path.Combine(folder, "copy.toml");
            MapFileService.Save(MapDocument.CreateEmpty(4, 4), path);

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

            var loaded = MapFileService.Load(path, loadTextures: false);
            Check("compat known and future triggers load", loaded.Triggers.Count == 2);
            var future = loaded.Triggers.Single(trigger => trigger.Id == "future");
            Check("compat unknown nested items are hidden",
                future.Events.Count == 0 && future.Conditions.Count == 0 && future.Actions.Count == 0);
            var known = loaded.Triggers.Single(trigger => trigger.Id == "known");
            Check("compat known items survive mixed arrays",
                known.Events.Count == 1 && known.Conditions.Count == 1 && known.Actions.Count == 1);
            Check("compat hidden events do not fail validation", TriggerValidator.Validate(loaded).Count == 0);

            loaded.Triggers.Single(trigger => trigger.Id == "known").Mode = TriggerMode.Once;
            loaded.Variables[0].InitialValue = TriggerValue.FromBool(false);
            MapFileService.Save(loaded, path);

            var saved = File.ReadAllText(path);
            var markers = new[]
            {
                "region-extra", "shape-extra", "variable-extra", "trigger-extra",
                "event-extra", "condition-extra", "action-extra",
                "futureEventData", "futureConditionData", "futureActionData",
                "mixedConditionData", "mixedActionData",
            };
            Check("compat unknown fields survive save",
                markers.All(marker => Count(saved, marker) == 1));
            Check("compat unknown types survive save",
                saved.Contains("type = \"futureEvent\"") &&
                saved.Contains("type = \"futureCondition\"") &&
                saved.Contains("type = \"futureAction\""));
            Check("compat known edit is written", saved.Contains("mode = \"once\""));

            var reloaded = MapFileService.Load(path, loadTextures: false);
            var futureReloaded = reloaded.Triggers.Single(trigger => trigger.Id == "future");
            Check("compat unknown nested items reload",
                futureReloaded.Events.Count == 0 && futureReloaded.Conditions.Count == 0 &&
                futureReloaded.Actions.Count == 0);
            Check("compat reload still validates", TriggerValidator.Validate(reloaded).Count == 0);

            MapFileService.Save(reloaded, copy);
            var copyText = File.ReadAllText(copy);
            Check("compat second save is stable", markers.All(marker => Count(copyText, marker) == 1));
        }
        catch (Exception exception)
        {
            failures++;
            Console.WriteLine($"FAIL trigger compatibility test: {exception.GetType().Name}: {exception.Message}");
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // Leftover scratch files are harmless.
            }
        }

        return failures;
    }
}
