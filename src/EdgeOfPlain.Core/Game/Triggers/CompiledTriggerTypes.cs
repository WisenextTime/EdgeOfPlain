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
	private static readonly QueryDescription _transformQuery =
		new QueryDescription().WithAll<TransformComponent>();

	private readonly List<UnitId> _crossings = [];

	protected CompiledRegion Region { get; } = region;

	public void CollectOccurrences(in TriggerContext context, List<TriggerOccurrence> output)
	{
		var world = context.World;
		_crossings.Clear();
		var forEach = new CollectCrossingsForEach(this, world, _crossings);
		world.World.InlineEntityQuery<CollectCrossingsForEach, TransformComponent>(in _transformQuery, ref forEach);

		_crossings.Sort();
		for (var i = 0; i < _crossings.Count; i++)
			output.Add(new TriggerOccurrence(_crossings[i]));
		_crossings.Clear();
	}

	protected abstract bool IsCrossing(in TransformComponent transform);

	private struct CollectCrossingsForEach(RegionCrossingEvent owner, GameWorld world, List<UnitId> crossings)
		: IForEachWithEntity<TransformComponent>
	{
		public void Update(Entity entity, ref TransformComponent transform)
		{
			if (world.Units.TryGet(entity, out var unitId) && owner.IsCrossing(in transform))
				crossings.Add(unitId);
		}
	}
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
