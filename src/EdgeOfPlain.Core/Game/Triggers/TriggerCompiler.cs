using System;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.Core.Game.Triggers;

internal static class TriggerCompiler
{
	public static TriggerCompileResult Compile(
		Map map,
		TriggerRegistry registry,
		ContentStore contentStore,
		LocalizationStore localization,
		TriggerCompileOptions? options = null)
	{
		var diagnostics = new List<TriggerDiagnostic>();
		var warnings = new List<string>();

		var variableDefs = map.Variables ?? new List<VariableDef>();
		var compiledVariables = new CompiledVariable[variableDefs.Count];
		var variablesById = new Dictionary<string, int>(StringComparer.Ordinal);
		for (var i = 0; i < variableDefs.Count; i++)
		{
			var def = variableDefs[i];

			if (string.IsNullOrWhiteSpace(def.Id))
			{
				diagnostics.Add(Error("error-trigger-variable-id-missing",
					localization.GetMessage("error-trigger-variable-id-missing", ("index", i + 1))));
				continue;
			}

			if (variablesById.ContainsKey(def.Id))
			{
				diagnostics.Add(Error("error-trigger-variable-duplicate",
					localization.GetMessage("error-trigger-variable-duplicate", ("id", def.Id))));
				continue;
			}

			if (!IsVariableType(def.InitialValue.Type))
			{
				diagnostics.Add(Error("error-trigger-variable-type-invalid",
					localization.GetMessage("error-trigger-variable-type-invalid", ("id", def.Id))));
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
				diagnostics.Add(Error("error-trigger-region-id-missing",
					localization.GetMessage("error-trigger-region-id-missing", ("index", i + 1))));
				continue;
			}

			if (regionsById.ContainsKey(def.Id))
			{
				diagnostics.Add(Error("error-trigger-region-duplicate",
					localization.GetMessage("error-trigger-region-duplicate", ("id", def.Id))));
				continue;
			}

			var reason = def.Shape.Validate(localization);
			if (!string.IsNullOrEmpty(reason))
			{
				diagnostics.Add(Error("error-trigger-region-invalid-shape",
					localization.GetMessage("error-trigger-region-invalid-shape", ("id", def.Id), ("reason", reason))));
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
				? localization.GetMessage("error-trigger-label-unnamed", ("index", i + 1))
				: localization.GetMessage("error-trigger-label-named", ("id", def.Id));

			if (string.IsNullOrWhiteSpace(def.Id))
			{
				diagnostics.Add(Error("error-trigger-id-missing",
					localization.GetMessage("error-trigger-id-missing", ("index", i + 1))));
				continue;
			}

			if (!triggersById.TryAdd(def.Id, i))
			{
				diagnostics.Add(Error("error-trigger-duplicate",
					localization.GetMessage("error-trigger-duplicate", ("id", def.Id)), def.Id));
			}
		}

		for (var i = 0; i < triggerDefs.Count; i++)
		{
			var def = triggerDefs[i];
			var label = triggerIds[i];

			if (def.Mode is not (TriggerMode.Repeatable or TriggerMode.Once))
				diagnostics.Add(Error("error-trigger-mode-invalid",
					localization.GetMessage("error-trigger-mode-invalid", ("trigger", label)), def.Id));

			var compileContext = new TriggerCompileContext(
				i,
				def.Id,
				label,
				diagnostics,
				compiledVariables,
				variablesById,
				compiledRegions,
				regionsById,
				triggersById,
				adjacency,
				incomingCalls,
				contentStore,
				localization);

			var events = new List<ITriggerEvent>();
			var eventDefs = def.Events;
			var hasExternalEvents = options?.HasPreservedExternalEvents?.Invoke(def) == true;
			if (eventDefs.Count == 0 && !hasExternalEvents)
				diagnostics.Add(Error("error-trigger-events-empty",
					localization.GetMessage("error-trigger-events-empty", ("trigger", label)), def.Id));

			foreach (var eventDef in eventDefs)
			{
				var errorCount = diagnostics.Count;
				if (!registry.TryCompileEvent(eventDef, compileContext, out var compiledEvent))
				{
					diagnostics.Add(Error("error-trigger-event-unsupported",
						$"{label} contains unsupported event type \"{eventDef.GetType().Name}\".", def.Id));
					continue;
				}

				if (compiledEvent is null)
				{
					if (diagnostics.Count == errorCount)
						diagnostics.Add(Error("error-trigger-event-compile-failed",
							$"{label} failed to compile an event.", def.Id));
					continue;
				}

				events.Add(compiledEvent);
			}

			var conditions = new List<ITriggerCondition>();
			foreach (var conditionDef in def.Conditions)
			{
				var errorCount = diagnostics.Count;
				if (!registry.TryCompileCondition(conditionDef, compileContext, out var condition))
				{
					diagnostics.Add(Error("error-trigger-condition-unsupported",
						localization.GetMessage("error-trigger-condition-unsupported",
							("trigger", label), ("type", conditionDef.GetType().Name)), def.Id));
					continue;
				}

				if (condition is null)
				{
					if (diagnostics.Count == errorCount)
						diagnostics.Add(Error("error-trigger-condition-compile-failed",
							localization.GetMessage("error-trigger-condition-compile-failed", ("trigger", label)), def.Id));
					continue;
				}

				conditions.Add(condition);
			}

			var actions = new List<ITriggerAction>();
			foreach (var actionDef in def.Actions)
			{
				var errorCount = diagnostics.Count;
				if (!registry.TryCompileAction(actionDef, compileContext, out var action))
				{
					diagnostics.Add(Error("error-trigger-action-unsupported",
						localization.GetMessage("error-trigger-action-unsupported",
							("trigger", label), ("type", actionDef.GetType().Name)), def.Id));
					continue;
				}

				if (action is null)
				{
					if (diagnostics.Count == errorCount)
						diagnostics.Add(Error("error-trigger-action-compile-failed",
							localization.GetMessage("error-trigger-action-compile-failed", ("trigger", label)), def.Id));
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
		{
			var message = localization.GetMessage(
				"error-trigger-call-cycle",
				("chain", string.Join(" -> ", cycle.Select(index =>
					string.IsNullOrWhiteSpace(triggerDefs[index].Id) ? triggerIds[index] : triggerDefs[index].Id))));
			diagnostics.Add(Error("error-trigger-call-cycle", message));
		}

		for (var i = 0; i < triggerDefs.Count; i++)
		{
			var def = triggerDefs[i];
			if (incomingCalls[i] > 0) continue;
			if (options?.HasPreservedExternalEvents?.Invoke(def) == true) continue;

			if (def.Events is { Count: > 0 } eventDefs && eventDefs.All(eventDef => eventDef is NeverEventDef))
			{
				var message = localization.GetMessage("warning-trigger-only-never-unreferenced", ("id", def.Id));
				warnings.Add(message);
				diagnostics.Add(new TriggerDiagnostic(
					TriggerDiagnosticSeverity.Warning, "warning-trigger-only-never-unreferenced", message, def.Id));
			}
		}

		var hasErrors = diagnostics.Any(d => d.Severity == TriggerDiagnosticSeverity.Error);
		var program = hasErrors
			? null
			: new TriggerProgram(compiledRegions, compiledTriggers, compiledVariables, [.. warnings]);

		return new TriggerCompileResult(program, diagnostics);
	}

	private static TriggerDiagnostic Error(string code, string message, string? triggerId = null)
		=> new(TriggerDiagnosticSeverity.Error, code, message, triggerId);

	private static bool IsVariableType(TriggerVariableType type)
		=> type is TriggerVariableType.Bool or TriggerVariableType.Integer;
}
