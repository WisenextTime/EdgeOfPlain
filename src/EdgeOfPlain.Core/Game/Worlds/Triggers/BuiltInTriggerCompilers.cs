using System;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Worlds.Maps;

namespace EdgeOfPlain.Core.Game.Worlds.Triggers;

internal sealed class VariableCompareConditionCompiler : ITriggerConditionCompiler<VariableCompareConditionDef>
{
	public ITriggerCondition? Compile(VariableCompareConditionDef definition, TriggerCompileContext context)
	{
		if (string.IsNullOrWhiteSpace(definition.Variable))
		{
			context.AddError($"{context.TriggerLabel} 的 variableCompare 缺少 variable。");
			return null;
		}

		if (!context.TryGetVariable(definition.Variable, out var variable))
		{
			context.AddError($"{context.TriggerLabel} 的 variableCompare 引用了未定义变量 \"{definition.Variable}\"。");
			return null;
		}

		if (!IsComparison(definition.Operator))
		{
			context.AddError($"{context.TriggerLabel} 的 variableCompare 运算符无效。");
			return null;
		}

		if (variable.Type != definition.Value.Type)
		{
			context.AddError(
				$"{context.TriggerLabel} 的 variableCompare 比较值类型与变量 \"{definition.Variable}\" 的类型不一致。");
			return null;
		}

		if (variable.Type == TriggerVariableType.Bool &&
		    definition.Operator is not (TriggerComparison.Equal or TriggerComparison.NotEqual))
		{
			context.AddError(
				$"{context.TriggerLabel} 的 bool 变量 \"{definition.Variable}\" 只能使用 == 或 != 比较。");
			return null;
		}

		return new VariableCompareCondition(variable.Index, definition.Operator, definition.Value);
	}

	private static bool IsComparison(TriggerComparison comparison)
		=> comparison is TriggerComparison.Equal or TriggerComparison.NotEqual or
			TriggerComparison.Greater or TriggerComparison.GreaterOrEqual or
			TriggerComparison.Less or TriggerComparison.LessOrEqual;
}

internal sealed class SpawnUnitActionCompiler : ITriggerActionCompiler<SpawnUnitActionDef>
{
	public ITriggerAction? Compile(SpawnUnitActionDef definition, TriggerCompileContext context)
	{
		if (string.IsNullOrWhiteSpace(definition.Entity))
		{
			context.AddError($"{context.TriggerLabel} 的 spawnUnit 缺少 entity。");
			return null;
		}

		var entity = ContentStore.Get<EntityDef>(definition.Entity);
		if (entity is null)
		{
			context.AddError($"{context.TriggerLabel} 的 spawnUnit 引用了未注册实体 \"{definition.Entity}\"。");
			return null;
		}

		if (string.IsNullOrWhiteSpace(definition.At))
		{
			context.AddError($"{context.TriggerLabel} 的 spawnUnit 缺少 at。");
			return null;
		}

		if (!context.TryGetRegion(definition.At, out var region))
		{
			context.AddError($"{context.TriggerLabel} 的 spawnUnit 引用了未定义区域 \"{definition.At}\"。");
			return null;
		}

		if (region.Shape is not PointRegionShapeDef point)
		{
			context.AddError($"{context.TriggerLabel} 的 spawnUnit 区域 \"{definition.At}\" 必须是 point 形状。");
			return null;
		}

		return new SpawnUnitAction(entity, point.Position, definition.Owner, definition.Rotation);
	}
}

internal sealed class SetVariableActionCompiler : ITriggerActionCompiler<SetVariableActionDef>
{
	public ITriggerAction? Compile(SetVariableActionDef definition, TriggerCompileContext context)
	{
		if (string.IsNullOrWhiteSpace(definition.Variable))
		{
			context.AddError($"{context.TriggerLabel} 的 setVariable 缺少 variable。");
			return null;
		}

		if (!context.TryGetVariable(definition.Variable, out var variable))
		{
			context.AddError($"{context.TriggerLabel} 的 setVariable 引用了未定义变量 \"{definition.Variable}\"。");
			return null;
		}

		if (variable.Type != definition.Value.Type)
		{
			context.AddError(
				$"{context.TriggerLabel} 的 setVariable 值类型与变量 \"{definition.Variable}\" 的类型不一致。");
			return null;
		}

		return new SetVariableAction(variable.Index, definition.Value);
	}
}

internal sealed class CallTriggerActionCompiler : ITriggerActionCompiler<CallTriggerActionDef>
{
	public ITriggerAction? Compile(CallTriggerActionDef definition, TriggerCompileContext context)
	{
		if (string.IsNullOrWhiteSpace(definition.Trigger))
		{
			context.AddError($"{context.TriggerLabel} 的 callTrigger 缺少 trigger。");
			return null;
		}

		if (!context.TryGetTrigger(definition.Trigger, out var targetIndex))
		{
			context.AddError($"{context.TriggerLabel} 的 callTrigger 引用了未定义触发器 \"{definition.Trigger}\"。");
			return null;
		}

		context.RecordCall(targetIndex);
		return new CallTriggerAction(targetIndex);
	}
}
