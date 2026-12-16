using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.Core.Localizations;

namespace EdgeOfPlain.Core.Game.Worlds.Triggers;

internal sealed class VariableCompareConditionCompiler : ITriggerConditionCompiler<VariableCompareConditionDef>
{
	public ITriggerCondition? Compile(VariableCompareConditionDef definition, TriggerCompileContext context)
	{
		if (string.IsNullOrWhiteSpace(definition.Variable))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-variable-compare-missing-variable",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetVariable(definition.Variable, out var variable))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-variable-compare-undefined-variable",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
			return null;
		}

		if (!IsComparison(definition.Operator))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-variable-compare-invalid-operator",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (variable.Type != definition.Value.Type)
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-variable-compare-value-type-mismatch",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
			return null;
		}

		if (variable.Type == TriggerVariableType.Bool &&
		    definition.Operator is not (TriggerComparison.Equal or TriggerComparison.NotEqual))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-variable-compare-bool-operator",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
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
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-missing-entity",
				("trigger", context.TriggerLabel)));
			return null;
		}

		var entity = ContentStore.Get<EntityDef>(definition.Entity);
		if (entity is null)
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-entity-not-registered",
				("trigger", context.TriggerLabel), ("entity", definition.Entity)));
			return null;
		}

		if (string.IsNullOrWhiteSpace(definition.At))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-missing-at",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetRegion(definition.At, out var region))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-undefined-region",
				("trigger", context.TriggerLabel), ("at", definition.At)));
			return null;
		}

		if (region.Shape is not PointRegionShapeDef point)
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-region-not-point",
				("trigger", context.TriggerLabel), ("at", definition.At)));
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
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-set-variable-missing-variable",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetVariable(definition.Variable, out var variable))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-set-variable-undefined-variable",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
			return null;
		}

		if (variable.Type != definition.Value.Type)
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-set-variable-value-type-mismatch",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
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
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-call-trigger-missing-trigger",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetTrigger(definition.Trigger, out var targetIndex))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-call-trigger-undefined-trigger",
				("trigger", context.TriggerLabel), ("target", definition.Trigger)));
			return null;
		}

		context.RecordCall(targetIndex);
		return new CallTriggerAction(targetIndex);
	}
}
