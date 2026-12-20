using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.Core.Game.Triggers;

internal sealed class MapStartEventCompiler : ITriggerEventCompiler<MapStartEventDef>
{
	public ITriggerEvent Compile(MapStartEventDef definition, TriggerCompileContext context)
		=> new MapStartEvent();
}

internal sealed class NeverEventCompiler : ITriggerEventCompiler<NeverEventDef>
{
	public ITriggerEvent Compile(NeverEventDef definition, TriggerCompileContext context)
		=> new NeverEvent();
}

internal sealed class EveryTickEventCompiler : ITriggerEventCompiler<EveryTickEventDef>
{
	public ITriggerEvent? Compile(EveryTickEventDef definition, TriggerCompileContext context)
	{
		if (definition.Tick <= 0)
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-every-tick-invalid", ("trigger", context.TriggerLabel)));
			return null;
		}

		return new EveryTickEvent(definition.Tick);
	}
}

internal sealed class EnterEventCompiler : ITriggerEventCompiler<EnterEventDef>
{
	public ITriggerEvent? Compile(EnterEventDef definition, TriggerCompileContext context)
		=> CompileRegionCrossing(definition.Region, true, context);

	internal static ITriggerEvent? CompileRegionCrossing(string regionId, bool entering, TriggerCompileContext context)
	{
		var eventName = entering ? "enter" : "exit";
		if (string.IsNullOrWhiteSpace(regionId))
		{
			context.AddError(context.Localization.GetMessage(
				$"error-trigger-{eventName}-missing-region", ("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetRegion(regionId, out var region))
		{
			context.AddError(context.Localization.GetMessage(
				$"error-trigger-{eventName}-undefined-region",
				("trigger", context.TriggerLabel), ("region", regionId)));
			return null;
		}

		return entering ? new EnterEvent(region) : new ExitEvent(region);
	}
}

internal sealed class ExitEventCompiler : ITriggerEventCompiler<ExitEventDef>
{
	public ITriggerEvent? Compile(ExitEventDef definition, TriggerCompileContext context)
		=> EnterEventCompiler.CompileRegionCrossing(definition.Region, false, context);
}
