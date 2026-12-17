using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.Core.Localizations;
using Tomlyn.Serialization;
using EdgeOfPlain.Core.Game.Worlds.Triggers;

namespace EdgeOfPlain.Core.Content.Triggers.Actions;

[ContentTypeName("callTrigger")]
public sealed class CallTriggerActionDef : TriggerActionDef
{
	[TomlRequired]
	[MapReference(MapReferenceKind.Trigger)]
	public string Trigger { get; set; } = string.Empty;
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

internal sealed class CallTriggerAction(int targetIndex) : ITriggerAction
{
	public void Execute(in TriggerContext context)
		=> context.Runtime.ExecuteCalled(in context, targetIndex);
}
