using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Content.Triggers.Actions;
using EdgeOfPlain.Core.Content.Triggers.Conditions;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.MapEditor.Models;
using FixedMathSharp;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Checks the trigger layer the same way the game's trigger compiler does, so the editor can
/// show problems before the map is loaded by the game.
/// </summary>
public static class TriggerValidator
{
    public static IReadOnlyList<string> Validate(MapDocument document)
    {
        var issues = new List<string>();
        var variables = new Dictionary<string, VariableDef>(StringComparer.Ordinal);
        for (var index = 0; index < document.Variables.Count; index++)
        {
            var def = document.Variables[index];
            if (string.IsNullOrWhiteSpace(def.Id))
            {
                issues.Add(LocalizationService.Format("Trigger.Issue.VariableIdMissing", index + 1));
                continue;
            }

            if (variables.ContainsKey(def.Id))
            {
                issues.Add(LocalizationService.Format("Trigger.Issue.VariableDuplicate", def.Id));
                continue;
            }

            if (!IsVariableType(def.InitialValue.Type))
            {
                issues.Add(LocalizationService.Format("Trigger.Issue.VariableTypeInvalid", def.Id));
                continue;
            }

            variables.Add(def.Id, def);
        }

        var regions = new Dictionary<string, RegionShapeDef>(StringComparer.Ordinal);
        for (var index = 0; index < document.Regions.Count; index++)
        {
            var def = document.Regions[index];
            if (string.IsNullOrWhiteSpace(def.Id))
            {
                issues.Add(LocalizationService.Format("Trigger.Issue.RegionIdMissing", index + 1));
                continue;
            }

            if (regions.ContainsKey(def.Id))
            {
                issues.Add(LocalizationService.Format("Trigger.Issue.RegionDuplicate", def.Id));
                continue;
            }

            if (!ValidateShape(def.Shape, def.Id, issues))
            {
                continue;
            }

            regions.Add(def.Id, def.Shape);
        }

        var triggers = document.Triggers;
        var triggersById = new Dictionary<string, int>(StringComparer.Ordinal);
        var labels = new string[triggers.Count];
        for (var index = 0; index < triggers.Count; index++)
        {
            var def = triggers[index];
            labels[index] = string.IsNullOrWhiteSpace(def.Id) ? $"#{index + 1}" : def.Id;
            if (string.IsNullOrWhiteSpace(def.Id))
            {
                issues.Add(LocalizationService.Format("Trigger.Issue.TriggerIdMissing", index + 1));
                continue;
            }

            if (!triggersById.TryAdd(def.Id, index))
            {
                issues.Add(LocalizationService.Format("Trigger.Issue.TriggerDuplicate", def.Id));
            }
        }

        var adjacency = new List<int>[triggers.Count];
        for (var index = 0; index < adjacency.Length; index++)
        {
            adjacency[index] = [];
        }

        for (var index = 0; index < triggers.Count; index++)
        {
            var def = triggers[index];
            var label = labels[index];

            if (def.Mode is not (TriggerMode.Repeatable or TriggerMode.Once))
            {
                issues.Add(LocalizationService.Format("Trigger.Issue.ModeInvalid", label));
            }

            if (def.Events.Count == 0 && !document.HasHiddenTriggerEvents(def))
            {
                issues.Add(LocalizationService.Format("Trigger.Issue.NoEvents", label));
            }

            foreach (var conditionDef in def.Conditions)
            {
                switch (conditionDef)
                {
                    case VariableCompareConditionDef condition:
                        ValidateCondition(condition, label, variables, issues);
                        break;
                    default:
                        if (!IsRegistered<TriggerConditionDef>(conditionDef.GetType()))
                        {
                            issues.Add(LocalizationService.Format(
                                "Trigger.Issue.UnsupportedCondition", label, conditionDef.GetType().Name));
                        }

                        break;
                }
            }

            foreach (var actionDef in def.Actions)
            {
                switch (actionDef)
                {
                    case SpawnUnitActionDef spawn:
                        ValidateSpawn(spawn, label, regions, issues);
                        break;
                    case SetVariableActionDef setVariable:
                        ValidateSetVariable(setVariable, label, variables, issues);
                        break;
                    case CallTriggerActionDef call:
                        ValidateCall(call, index, label, triggersById, adjacency, issues);
                        break;
                    default:
                        if (!IsRegistered<TriggerActionDef>(actionDef.GetType()))
                        {
                            issues.Add(LocalizationService.Format(
                                "Trigger.Issue.UnsupportedAction", label, actionDef.GetType().Name));
                        }

                        break;
                }
            }
        }

        var colors = new byte[triggers.Count];
        var stack = new List<int>();
        List<int>? cycle = null;
        for (var index = 0; index < triggers.Count && cycle is null; index++)
        {
            if (colors[index] == 0 && Visit(index))
            {
                break;
            }
        }

        if (cycle is not null)
        {
            var chain = new List<string>(cycle.Count);
            foreach (var index in cycle)
            {
                chain.Add(labels[index]);
            }

            issues.Add(LocalizationService.Format("Trigger.Issue.CallCycle", string.Join(" -> ", chain)));
        }

        return issues;

        bool Visit(int node)
        {
            colors[node] = 1;
            stack.Add(node);

            foreach (var next in adjacency[node])
            {
                if (colors[next] == 1)
                {
                    var start = stack.IndexOf(next);
                    cycle = stack.GetRange(start, stack.Count - start);
                    cycle.Add(next);
                    return true;
                }

                if (colors[next] == 0 && Visit(next))
                {
                    return true;
                }
            }

            stack.RemoveAt(stack.Count - 1);
            colors[node] = 2;
            return false;
        }
    }

    private static void ValidateCondition(
        VariableCompareConditionDef condition,
        string label,
        Dictionary<string, VariableDef> variables,
        List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(condition.Variable))
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.ConditionMissingVariable", label));
            return;
        }

        if (!variables.TryGetValue(condition.Variable, out var variable))
        {
            issues.Add(LocalizationService.Format(
                "Trigger.Issue.ConditionUndefinedVariable", label, condition.Variable));
            return;
        }

        if (!IsComparison(condition.Operator))
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.InvalidOperator", label));
            return;
        }

        if (variable.InitialValue.Type != condition.Value.Type)
        {
            issues.Add(LocalizationService.Format(
                "Trigger.Issue.ConditionValueTypeMismatch", label, condition.Variable));
            return;
        }

        if (variable.InitialValue.Type == TriggerVariableType.Bool &&
            condition.Operator is not (TriggerComparison.Equal or TriggerComparison.NotEqual))
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.BoolOperator", label, condition.Variable));
        }
    }

    private static void ValidateSpawn(
        SpawnUnitActionDef spawn,
        string label,
        Dictionary<string, RegionShapeDef> regions,
        List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(spawn.Entity))
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.SpawnMissingEntity", label));
            return;
        }

        if (string.IsNullOrWhiteSpace(spawn.At))
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.SpawnMissingAt", label));
            return;
        }

        if (!regions.TryGetValue(spawn.At, out var shape))
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.SpawnUndefinedRegion", label, spawn.At));
            return;
        }

        if (shape is not PointRegionShapeDef)
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.SpawnRegionNotPoint", label, spawn.At));
        }
    }

    private static void ValidateSetVariable(
        SetVariableActionDef action,
        string label,
        Dictionary<string, VariableDef> variables,
        List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(action.Variable))
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.ActionMissingVariable", label));
            return;
        }

        if (!variables.TryGetValue(action.Variable, out var variable))
        {
            issues.Add(LocalizationService.Format(
                "Trigger.Issue.ActionUndefinedVariable", label, action.Variable));
            return;
        }

        if (variable.InitialValue.Type != action.Value.Type)
        {
            issues.Add(LocalizationService.Format(
                "Trigger.Issue.ActionValueTypeMismatch", label, action.Variable));
        }
    }

    private static void ValidateCall(
        CallTriggerActionDef call,
        int index,
        string label,
        Dictionary<string, int> triggersById,
        List<int>[] adjacency,
        List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(call.Trigger))
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.CallMissingTrigger", label));
            return;
        }

        if (!triggersById.TryGetValue(call.Trigger, out var target))
        {
            issues.Add(LocalizationService.Format("Trigger.Issue.CallUndefinedTrigger", label, call.Trigger));
            return;
        }

        adjacency[index].Add(target);
    }

    private static bool ValidateShape(RegionShapeDef shape, string id, List<string> issues)
    {
        switch (shape)
        {
            case PointRegionShapeDef:
                return true;
            case RectRegionShapeDef rect:
                if (rect.Size.X < Fixed64.Zero || rect.Size.Y < Fixed64.Zero)
                {
                    issues.Add(LocalizationService.Format("Trigger.Issue.RectSizeNegative", id));
                    return false;
                }

                return true;
            case CircleRegionShapeDef circle:
                if (circle.Radius < Fixed64.Zero)
                {
                    issues.Add(LocalizationService.Format("Trigger.Issue.CircleRadiusNegative", id));
                    return false;
                }

                return true;
            default:
                if (IsRegistered<RegionShapeDef>(shape.GetType())) return true;
                issues.Add(LocalizationService.Format("Trigger.Issue.RegionShapeInvalid", id));
                return false;
        }
    }

    private static bool IsRegistered<TBase>(Type type)
    {
        foreach (var entry in MapSchemaRegistry.BuildDerivedTypes<TBase>())
        {
            if (entry.DerivedType == type) return true;
        }

        return false;
    }

    private static bool IsVariableType(TriggerVariableType type)
        => type is TriggerVariableType.Bool or TriggerVariableType.Integer;

    private static bool IsComparison(TriggerComparison comparison)
        => comparison is TriggerComparison.Equal or TriggerComparison.NotEqual or
            TriggerComparison.Greater or TriggerComparison.GreaterOrEqual or
            TriggerComparison.Less or TriggerComparison.LessOrEqual;
}
