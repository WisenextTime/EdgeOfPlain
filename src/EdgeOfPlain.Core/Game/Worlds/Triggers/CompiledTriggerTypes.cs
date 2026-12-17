using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Worlds.Triggers;

internal sealed class MapStartEvent : ITriggerEvent
{
	public void CollectOccurrences(in TriggerContext context, List<TriggerOccurrence> output)
	{
		if (context.Tick == 1)
			output.Add(new TriggerOccurrence(UnitId.Invalid));
	}
}

internal sealed class NeverEvent : ITriggerEvent
{
	public void CollectOccurrences(in TriggerContext context, List<TriggerOccurrence> output)
	{
	}
}
