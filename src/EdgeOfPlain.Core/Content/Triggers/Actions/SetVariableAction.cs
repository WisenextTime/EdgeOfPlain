using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Localizations;
using Tomlyn.Serialization;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.Core.Game.Worlds.Triggers;

namespace EdgeOfPlain.Core.Content.Triggers.Actions;

[ContentTypeName("setVariable")]
public sealed class SetVariableActionDef : TriggerActionDef
{
	[TomlRequired]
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

internal sealed class SetVariableAction(int variableIndex, TriggerValue value) : ITriggerAction
{
	public void Execute(in TriggerContext context)
		=> context.Runtime.SetVariable(variableIndex, in value);
}
