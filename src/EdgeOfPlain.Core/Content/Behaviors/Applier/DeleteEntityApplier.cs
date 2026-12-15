using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.PathFinding;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Content.Behaviors.Applier;

public sealed class DeleteEntityApplier : ICommandApplier<DeleteEntityCommand>
{
	public void Apply(World world, in DeleteEntityCommand command)
	{
		var units = UnitRegistry.GetOrCreate(world);
		if (!units.TryResolve(world, command.Target, out var entity)) return;
		if (command.PlayerId >= 0 &&
			(!entity.TryGet<OwnerComponent>(out var owner) || owner.PlayerId != command.PlayerId)) return;

		var handle = new EntityHandle(entity);
		var pathfinding = WorldPathfinding.TryGet(world);
		pathfinding?.Occupancy.Remove(handle);
		pathfinding?.ClearPath(handle);

		units.Unregister(entity);
		world.Destroy(entity);
	}
}
