using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.PathFinding;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Content.Behaviors.Applier;

public sealed class SpawnEntityApplier : ICommandApplier<SpawnEntityCommand>
{
	public void Apply(World world, in SpawnEntityCommand command)
	{
		var entity = BlueprintManager.Create(world, command.Definition);
		entity.Set(command.Transform);
		entity.Set(new OwnerComponent(command.PlayerId));
		UnitRegistry.GetOrCreate(world).Register(entity);

		if (!command.Definition.EnableCollision) return;
		if (!entity.TryGet<BuildingComponent>(out var building)) return;
		if (!entity.TryGet<CollisionComponent>(out var collision) || !collision.EnableCollision) return;

		var pathfinding = WorldPathfinding.TryGet(world);
		if (pathfinding is null) return;

		pathfinding.Occupancy.Add(
			new EntityHandle(entity),
			building.Collision,
			command.Transform.Position,
			collision.Radius,
			pathfinding.Map);
	}
}
