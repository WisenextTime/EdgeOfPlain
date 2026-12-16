using System;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Exceptions;
using EdgeOfPlain.Core.Framework.Mods;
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

				switch (eventDef)
				{
					case MapStartEventDef:
						events.Add(new MapStartEvent());
						break;
					case NeverEventDef:
						events.Add(new NeverEvent());
						break;
					default:
						errors.Add($"{label} 包含不支持的事件类型 \"{eventDef.GetType().Name}\"。");
						break;
				}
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

				if (conditionDef is not VariableCompareConditionDef compare)
				{
					errors.Add($"{label} 包含不支持的 condition 类型 \"{conditionDef.GetType().Name}\"。");
					continue;
				}

				if (string.IsNullOrWhiteSpace(compare.Variable))
				{
					errors.Add($"{label} 的 variableCompare 缺少 variable。");
					continue;
				}

				if (!variablesById.TryGetValue(compare.Variable, out var variableIndex))
				{
					errors.Add($"{label} 的 variableCompare 引用了未定义变量 \"{compare.Variable}\"。");
					continue;
				}

				if (!IsComparison(compare.Operator))
				{
					errors.Add($"{label} 的 variableCompare 运算符无效。");
					continue;
				}

				var variableType = compiledVariables[variableIndex].Type;
				if (variableType != compare.Value.Type)
				{
					errors.Add(
						$"{label} 的 variableCompare 比较值类型与变量 \"{compare.Variable}\" 的类型不一致。");
					continue;
				}

				if (variableType == TriggerVariableType.Bool &&
				    compare.Operator is not (TriggerComparison.Equal or TriggerComparison.NotEqual))
				{
					errors.Add($"{label} 的 bool 变量 \"{compare.Variable}\" 只能使用 == 或 != 比较。");
					continue;
				}

				conditions.Add(new VariableCompareCondition(variableIndex, compare.Operator, compare.Value));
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

				switch (actionDef)
				{
					case SpawnUnitActionDef spawn:
						if (string.IsNullOrWhiteSpace(spawn.Entity))
						{
							errors.Add($"{label} 的 spawnUnit 缺少 entity。");
							break;
						}

						var entity = ContentStore.Get<EntityDef>(spawn.Entity);
						if (entity is null)
						{
							errors.Add($"{label} 的 spawnUnit 引用了未注册实体 \"{spawn.Entity}\"。");
							break;
						}

						if (string.IsNullOrWhiteSpace(spawn.At))
						{
							errors.Add($"{label} 的 spawnUnit 缺少 at。");
							break;
						}

						if (!regionsById.TryGetValue(spawn.At, out var regionIndex))
						{
							errors.Add($"{label} 的 spawnUnit 引用了未定义区域 \"{spawn.At}\"。");
							break;
						}

						if (compiledRegions[regionIndex].Shape is not PointRegionShapeDef point)
						{
							errors.Add($"{label} 的 spawnUnit 区域 \"{spawn.At}\" 必须是 point 形状。");
							break;
						}

						actions.Add(new SpawnUnitAction(entity, point.Position, spawn.Owner, spawn.Rotation));
						break;

					case SetVariableActionDef set:
						if (string.IsNullOrWhiteSpace(set.Variable))
						{
							errors.Add($"{label} 的 setVariable 缺少 variable。");
							break;
						}

						if (!variablesById.TryGetValue(set.Variable, out var variableIndex))
						{
							errors.Add($"{label} 的 setVariable 引用了未定义变量 \"{set.Variable}\"。");
							break;
						}

						if (compiledVariables[variableIndex].Type != set.Value.Type)
						{
							errors.Add(
								$"{label} 的 setVariable 值类型与变量 \"{set.Variable}\" 的类型不一致。");
							break;
						}

						actions.Add(new SetVariableAction(variableIndex, set.Value));
						break;

					case CallTriggerActionDef call:
						if (string.IsNullOrWhiteSpace(call.Trigger))
						{
							errors.Add($"{label} 的 callTrigger 缺少 trigger。");
							break;
						}

						if (!triggersById.TryGetValue(call.Trigger, out var targetIndex))
						{
							errors.Add($"{label} 的 callTrigger 引用了未定义触发器 \"{call.Trigger}\"。");
							break;
						}

						adjacency[i].Add(targetIndex);
						incomingCalls[targetIndex]++;
						actions.Add(new CallTriggerAction(targetIndex));
						break;

					default:
						errors.Add($"{label} 包含不支持的 action 类型 \"{actionDef.GetType().Name}\"。");
						break;
				}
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
		switch (shape)
		{
			case PointRegionShapeDef:
				reason = string.Empty;
				return true;
			case RectRegionShapeDef rect:
				if (rect.Size.X < Fixed64.Zero || rect.Size.Y < Fixed64.Zero)
				{
					reason = "矩形尺寸必须非负。";
					return false;
				}

				reason = string.Empty;
				return true;
			case CircleRegionShapeDef circle:
				if (circle.Radius < Fixed64.Zero)
				{
					reason = "圆形半径必须非负。";
					return false;
				}

				reason = string.Empty;
				return true;
			default:
				reason = "未知区域形状。";
				return false;
		}
	}

	private static bool IsVariableType(TriggerVariableType type)
		=> type is TriggerVariableType.Bool or TriggerVariableType.Integer;

	private static bool IsComparison(TriggerComparison comparison)
		=> comparison is TriggerComparison.Equal or TriggerComparison.NotEqual or
			TriggerComparison.Greater or TriggerComparison.GreaterOrEqual or
			TriggerComparison.Less or TriggerComparison.LessOrEqual;
}
