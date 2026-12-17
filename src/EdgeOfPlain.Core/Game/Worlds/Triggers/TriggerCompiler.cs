using System;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Core.Exceptions;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.Core.Localizations;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Worlds.Triggers;

internal static class TriggerCompiler
{
	public static TriggerProgram Compile(Map map)
	{
		var errors = new List<string>();
		var warnings = new List<string>();

		var variableDefs = map.Variables ?? new List<VariableDef>();
		var compiledVariables = new CompiledVariable[variableDefs.Count];
		var variablesById = new Dictionary<string, int>(StringComparer.Ordinal);
		for (var i = 0; i < variableDefs.Count; i++)
		{
			var def = variableDefs[i];

			if (string.IsNullOrWhiteSpace(def.Id))
			{
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-variable-id-missing", ("index", i + 1)));
				continue;
			}

			if (variablesById.ContainsKey(def.Id))
			{
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-variable-duplicate", ("id", def.Id)));
				continue;
			}

			if (!IsVariableType(def.InitialValue.Type))
			{
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-variable-type-invalid", ("id", def.Id)));
				continue;
			}

			compiledVariables[i] = new CompiledVariable(i, def.Id, def.InitialValue);
			variablesById.Add(def.Id, i);
		}

		var regionDefs = map.Regions ?? new List<RegionDef>();
		var compiledRegions = new CompiledRegion[regionDefs.Count];
		var regionsById = new Dictionary<string, int>(StringComparer.Ordinal);
		for (var i = 0; i < regionDefs.Count; i++)
		{
			var def = regionDefs[i];

			if (string.IsNullOrWhiteSpace(def.Id))
			{
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-region-id-missing", ("index", i + 1)));
				continue;
			}

			if (regionsById.ContainsKey(def.Id))
			{
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-region-duplicate", ("id", def.Id)));
				continue;
			}

			if (!ValidateShape(def.Shape, out var reason))
			{
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-region-invalid-shape", ("id", def.Id), ("reason", reason)));
				continue;
			}

			compiledRegions[i] = new CompiledRegion(i, def.Id, def.Shape);
			regionsById.Add(def.Id, i);
		}

		var triggerDefs = map.Triggers ?? new List<TriggerDef>();
		var compiledTriggers = new CompiledTrigger[triggerDefs.Count];
		var triggerIds = new string[triggerDefs.Count];
		var triggersById = new Dictionary<string, int>(StringComparer.Ordinal);
		var adjacency = new List<int>[triggerDefs.Count];
		var incomingCalls = new int[triggerDefs.Count];
		for (var i = 0; i < triggerDefs.Count; i++)
			adjacency[i] = [];

		for (var i = 0; i < triggerDefs.Count; i++)
		{
			var def = triggerDefs[i];

			triggerIds[i] = string.IsNullOrWhiteSpace(def.Id)
				? BundlersManager.GetMessage("error-trigger-label-unnamed", ("index", i + 1))
				: BundlersManager.GetMessage("error-trigger-label-named", ("id", def.Id));

			if (string.IsNullOrWhiteSpace(def.Id))
			{
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-id-missing", ("index", i + 1)));
				continue;
			}

			if (!triggersById.TryAdd(def.Id, i))
			{
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-duplicate", ("id", def.Id)));
			}

		}

		for (var i = 0; i < triggerDefs.Count; i++)
		{
			var def = triggerDefs[i];

			var label = triggerIds[i];

			if (def.Mode is not (TriggerMode.Repeatable or TriggerMode.Once))
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-mode-invalid", ("trigger", label)));

			var compileContext = new TriggerCompileContext(
				i,
				label,
				errors,
				compiledVariables,
				variablesById,
				compiledRegions,
				regionsById,
				triggersById,
				adjacency,
				incomingCalls);

			var events = new List<ITriggerEvent>();
			var eventDefs = def.Events;
			if (eventDefs.Count == 0)
				errors.Add(BundlersManager.GetMessage(
					"error-trigger-events-empty", ("trigger", label)));

			foreach (var eventDef in eventDefs)
			{
				ITriggerEvent? compiledEvent = eventDef switch
				{
					MapStartEventDef => new MapStartEvent(),
					NeverEventDef => new NeverEvent(),
					EveryTickEventDef everyTick => CompileEveryTickEvent(everyTick, compileContext),
					EnterEventDef enter => CompileEnterEvent(enter, compileContext),
					ExitEventDef exit => CompileExitEvent(exit, compileContext),
				};

				if (compiledEvent is not null) events.Add(compiledEvent);
			}

			var conditions = new List<ITriggerCondition>();
			var conditionDefs = def.Conditions;
			foreach (var conditionDef in conditionDefs)
			{

				var errorCount = errors.Count;
				if (!TriggerConditionRegistry.TryCompile(conditionDef, compileContext, out var condition))
				{
					errors.Add(BundlersManager.GetMessage(
						"error-trigger-condition-unsupported",
						("trigger", label), ("type", conditionDef.GetType().Name)));
					continue;
				}

				if (condition is null)
				{
					if (errors.Count == errorCount)
						errors.Add(BundlersManager.GetMessage(
							"error-trigger-condition-compile-failed", ("trigger", label)));
					continue;
				}

				conditions.Add(condition);
			}

			var actions = new List<ITriggerAction>();
			var actionDefs = def.Actions;
			foreach (var actionDef in actionDefs)
			{

				var errorCount = errors.Count;
				if (!TriggerActionRegistry.TryCompile(actionDef, compileContext, out var action))
				{
					errors.Add(BundlersManager.GetMessage(
						"error-trigger-action-unsupported",
						("trigger", label), ("type", actionDef.GetType().Name)));
					continue;
				}

				if (action is null)
				{
					if (errors.Count == errorCount)
						errors.Add(BundlersManager.GetMessage(
							"error-trigger-action-compile-failed", ("trigger", label)));
					continue;
				}

				actions.Add(action);
			}

			compiledTriggers[i] = new CompiledTrigger(
				i,
				def.Id,
				def.Mode,
				def.Enabled,
				[.. events],
				[.. conditions],
				[.. actions]);
		}

		var colors = new byte[triggerDefs.Count];
		var stack = new List<int>();
		List<int>? cycle = null;
		for (var i = 0; i < triggerDefs.Count && cycle is null; i++)
			if (colors[i] == 0 && Visit(i))
				break;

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

				if (colors[next] == 0 && Visit(next)) return true;
			}

			stack.RemoveAt(stack.Count - 1);
			colors[node] = 2;
			return false;
		}

		if (cycle is not null)
			errors.Add(BundlersManager.GetMessage(
				"error-trigger-call-cycle",
				("chain", string.Join(" -> ", cycle.Select(index =>
					string.IsNullOrWhiteSpace(triggerDefs[index].Id) ? triggerIds[index] : triggerDefs[index].Id)))));

		for (var i = 0; i < triggerDefs.Count; i++)
		{
			var def = triggerDefs[i];
			if (incomingCalls[i] > 0) continue;

			if (def.Events is { Count: > 0 } eventDefs && eventDefs.All(eventDef => eventDef is NeverEventDef))
				warnings.Add(BundlersManager.GetMessage(
					"warning-trigger-only-never-unreferenced", ("id", def.Id)));
		}

		if (errors.Count > 0)
			throw new MapException(
				BundlersManager.GetMessage("error-trigger-invalid-definition") +
				"\n - " + string.Join("\n - ", errors));

		return new TriggerProgram(compiledRegions, compiledTriggers, compiledVariables, [.. warnings]);
	}

	private static ITriggerEvent? CompileEveryTickEvent(
		EveryTickEventDef definition,
		TriggerCompileContext context)
	{
		if (definition.Tick <= 0)
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-every-tick-invalid", ("trigger", context.TriggerLabel)));
			return null;
		}

		return new EveryTickEvent(definition.Tick);
	}

	private static ITriggerEvent? CompileEnterEvent(EnterEventDef definition, TriggerCompileContext context)
		=> CompileRegionCrossingEvent(definition.Region, true, context);

	private static ITriggerEvent? CompileExitEvent(ExitEventDef definition, TriggerCompileContext context)
		=> CompileRegionCrossingEvent(definition.Region, false, context);

	private static ITriggerEvent? CompileRegionCrossingEvent(
		string regionId,
		bool entering,
		TriggerCompileContext context)
	{
		var eventName = entering ? "enter" : "exit";
		if (string.IsNullOrWhiteSpace(regionId))
		{
			context.AddError(BundlersManager.GetMessage(
				$"error-trigger-{eventName}-missing-region", ("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetRegion(regionId, out var region))
		{
			context.AddError(BundlersManager.GetMessage(
				$"error-trigger-{eventName}-undefined-region",
				("trigger", context.TriggerLabel), ("region", regionId)));
			return null;
		}

		return entering ? new EnterEvent(region) : new ExitEvent(region);
	}

	private static bool ValidateShape(RegionShapeDef shape, out string reason)
	{
		reason = shape switch
		{
			PointRegionShapeDef => string.Empty,
			RectRegionShapeDef rect => rect.Size.X < Fixed64.Zero || rect.Size.Y < Fixed64.Zero
				? BundlersManager.GetMessage("error-trigger-rect-size-negative")
				: string.Empty,
			CircleRegionShapeDef circle => circle.Radius < Fixed64.Zero
				? BundlersManager.GetMessage("error-trigger-circle-radius-negative")
				: string.Empty,
		};
		return reason.Length == 0;
	}

	private static bool IsVariableType(TriggerVariableType type)
		=> type is TriggerVariableType.Bool or TriggerVariableType.Integer;
}
