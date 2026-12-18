using System.Collections.Generic;
using Arch.Core;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Triggers;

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

internal sealed class EveryTickEvent(int tick) : ITriggerEvent
{
	public void CollectOccurrences(in TriggerContext context, List<TriggerOccurrence> output)
	{
		if (tick <= 0 || context.Tick < 1) return;
		if ((context.Tick - 1) % tick != 0) return;

		output.Add(new TriggerOccurrence(UnitId.Invalid));
	}
}

internal abstract class RegionCrossingEvent(CompiledRegion region) : ITriggerEvent
{
	protected CompiledRegion Region { get; } = region;

	public void CollectOccurrences(in TriggerContext context, List<TriggerOccurrence> output)
	{
		var world = context.World;
		var crossings = new List<UnitId>();
		var query = new QueryDescription().WithAll<TransformComponent>();

		world.World.Query(query, (Entity entity, ref TransformComponent transform) =>
		{
			if (world.Units.TryGet(entity, out var unitId) && IsCrossing(in transform))
				crossings.Add(unitId);
		});

		crossings.Sort();
		foreach (var unitId in crossings) output.Add(new TriggerOccurrence(unitId));
	}

	protected abstract bool IsCrossing(in TransformComponent transform);
}

internal sealed class EnterEvent(CompiledRegion region) : RegionCrossingEvent(region)
{
	protected override bool IsCrossing(in TransformComponent transform)
		=> !Region.Shape.Contains(transform.PreviousPosition) && Region.Shape.Contains(transform.Position);
}

internal sealed class ExitEvent(CompiledRegion region) : RegionCrossingEvent(region)
{
	protected override bool IsCrossing(in TransformComponent transform)
		=> Region.Shape.Contains(transform.PreviousPosition) && !Region.Shape.Contains(transform.Position);
}
