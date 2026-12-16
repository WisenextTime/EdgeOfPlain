using System;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Core.Exceptions;
using EdgeOfPlain.Core.Game.Worlds.Maps;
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
			if (def is null)
			{
				errors.Add($"第 {i + 1} 个变量为空。");
				continue;
			}

			if (string.IsNullOrWhiteSpace(def.Id))
			{
				errors.Add($"第 {i + 1} 个变量缺少 id。");
				continue;
			}

			if (variablesById.ContainsKey(def.Id))
			{
				errors.Add($"重复的变量 id \"{def.Id}\"。");
				continue;
			}

			if (!IsVariableType(def.InitialValue.Type))
			{
				errors.Add($"变量 \"{def.Id}\" 的值类型无效。");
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
			if (def is null)
			{
				errors.Add($"第 {i + 1} 个区域为空。");
				continue;
			}

			if (string.IsNullOrWhiteSpace(def.Id))
			{
				errors.Add($"第 {i + 1} 个区域缺少 id。");
				continue;
			}

			if (regionsById.ContainsKey(def.Id))
			{
				errors.Add($"重复的区域 id \"{def.Id}\"。");
				continue;
			}

			if (def.Shape is null)
			{
				errors.Add($"区域 \"{def.Id}\" 缺少形状。");
				continue;
			}

			if (!ValidateShape(def.Shape, out var reason))
			{
				errors.Add($"区域 \"{def.Id}\" 形状无效：{reason}");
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
			if (def is null)
			{
				triggerIds[i] = "(null)";
				errors.Add($"第 {i + 1} 个触发器为空。");
				continue;
			}

			triggerIds[i] = string.IsNullOrWhiteSpace(def.Id) ? "(未命名)" : def.Id;

			if (string.IsNullOrWhiteSpace(def.Id))
			{
				errors.Add($"第 {i + 1} 个触发器缺少 id。");
				continue;
			}

			if (triggersById.ContainsKey(def.Id))
			{
				errors.Add($"重复的触发器 id \"{def.Id}\"。");
				continue;
			}

			triggersById.Add(def.Id, i);
		}

		for (var i = 0; i < triggerDefs.Count; i++)
		{
			var def = triggerDefs[i];
			if (def is null) continue;

			var label = string.IsNullOrWhiteSpace(def.Id) ? $"第 {i + 1} 个触发器" : $"触发器 \"{def.Id}\"";

			if (def.Mode is not (TriggerMode.Repeatable or TriggerMode.Once))
				errors.Add($"{label} 的 mode 无效。");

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
			var eventDefs = def.Events ?? new List<TriggerEventDef>();
			if (eventDefs.Count == 0)
				errors.Add($"{label} 至少需要一个事件。");

			foreach (var eventDef in eventDefs)
			{
				if (eventDef is null)
				{
					errors.Add($"{label} 包含空的事件。");
					continue;
				}

				events.Add(eventDef switch
				{
					MapStartEventDef => new MapStartEvent(),
					NeverEventDef => new NeverEvent(),
				});
			}

			var conditions = new List<ITriggerCondition>();
			var conditionDefs = def.Conditions ?? new List<TriggerConditionDef>();
			foreach (var conditionDef in conditionDefs)
			{
				if (conditionDef is null)
				{
					errors.Add($"{label} 包含空的 condition。");
					continue;
				}

				var errorCount = errors.Count;
				if (!TriggerConditionRegistry.TryCompile(conditionDef, compileContext, out var condition))
				{
					errors.Add($"{label} 包含不支持的 condition 类型 \"{conditionDef.GetType().Name}\"。");
					continue;
				}

				if (condition is null)
				{
					if (errors.Count == errorCount)
						errors.Add($"{label} 的 condition 编译失败。");
					continue;
				}

				conditions.Add(condition);
			}

			var actions = new List<ITriggerAction>();
			var actionDefs = def.Actions ?? new List<TriggerActionDef>();
			foreach (var actionDef in actionDefs)
			{
				if (actionDef is null)
				{
					errors.Add($"{label} 包含空的 action。");
					continue;
				}

				var errorCount = errors.Count;
				if (!TriggerActionRegistry.TryCompile(actionDef, compileContext, out var action))
				{
					errors.Add($"{label} 包含不支持的 action 类型 \"{actionDef.GetType().Name}\"。");
					continue;
				}

				if (action is null)
				{
					if (errors.Count == errorCount)
						errors.Add($"{label} 的 action 编译失败。");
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
			errors.Add($"callTrigger 形成循环调用：{string.Join(" -> ", cycle.Select(index => triggerIds[index]))}。");

		for (var i = 0; i < triggerDefs.Count; i++)
		{
			var def = triggerDefs[i];
			if (def is null || incomingCalls[i] > 0) continue;

			if (def.Events is { Count: > 0 } eventDefs && eventDefs.All(eventDef => eventDef is NeverEventDef))
				warnings.Add($"触发器 \"{def.Id}\" 只含 never 事件，且未被任何 callTrigger 引用。");
		}

		if (errors.Count > 0)
			throw new MapException("Trigger 定义无效:\n - " + string.Join("\n - ", errors));

		return new TriggerProgram(compiledRegions, compiledTriggers, compiledVariables, [.. warnings]);
	}

	private static bool ValidateShape(RegionShapeDef shape, out string reason)
	{
		reason = shape switch
		{
			PointRegionShapeDef => string.Empty,
			RectRegionShapeDef rect => rect.Size.X < Fixed64.Zero || rect.Size.Y < Fixed64.Zero
				? "矩形尺寸必须非负。"
				: string.Empty,
			CircleRegionShapeDef circle => circle.Radius < Fixed64.Zero
				? "圆形半径必须非负。"
				: string.Empty,
		};
		return reason.Length == 0;
	}

	private static bool IsVariableType(TriggerVariableType type)
		=> type is TriggerVariableType.Bool or TriggerVariableType.Integer;
}
