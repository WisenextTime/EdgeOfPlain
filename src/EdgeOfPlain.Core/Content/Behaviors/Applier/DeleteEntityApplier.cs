using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Content.Behaviors.Turrets;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Content.Components.Turrets;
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

		if (entity.TryGet<TurretHostComponent>(out var host) && host.Count > 0)
		{
			TurretHierarchy.GetOrCreate(world).DestroyChildren(world, entity);
		}
		else if (entity.Has<TurretMountComponent>() && TurretHierarchy.TryGet(world) is { } hierarchy)
		{
			if (hierarchy.TryGetParent(world, entity, out var parent) &&
			    parent.TryGet<TurretHostComponent>(out var parentHost) &&
			    parentHost.Count > 0)
			{
				parentHost.Count--;
				parent.Set(parentHost);
			}

			hierarchy.Detach(entity);
		}

		units.Unregister(entity);
		world.Destroy(entity);
	}
}
