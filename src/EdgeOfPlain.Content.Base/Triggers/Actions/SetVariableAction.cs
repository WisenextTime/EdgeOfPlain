using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Triggers;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Content.Base.Triggers.Actions;

[ContentTypeName("setVariable")]
public sealed class SetVariableActionDef : TriggerActionDef
{
	[TomlRequired]
	[MapReference(MapReferenceKind.Variable)]
	public string Variable { get; set; } = string.Empty;

	[TomlRequired]
	[TomlConverter(typeof(TriggerValueConverter))]
	public TriggerValue Value { get; set; }
}

internal sealed class SetVariableActionCompiler : ITriggerActionCompiler<SetVariableActionDef>
{
	public ITriggerAction? Compile(SetVariableActionDef definition, TriggerCompileContext context)
	{
		if (string.IsNullOrWhiteSpace(definition.Variable))
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-set-variable-missing-variable",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetVariable(definition.Variable, out var variable))
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-set-variable-undefined-variable",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
			return null;
		}

		if (variable.Type != definition.Value.Type)
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-set-variable-value-type-mismatch",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
			return null;
		}

		return new SetVariableAction(variable.Index, definition.Value);
	}
}

internal sealed class SetVariableAction(int variableIndex, TriggerValue value) : ITriggerAction
{
	public void Execute(in TriggerContext context)
		=> context.Runtime.SetVariable(variableIndex, in value);
}
