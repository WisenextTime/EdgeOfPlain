using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Content.Commands;

public sealed class SpawnEntityApplier : ICommandApplier<SpawnEntityCommand>
{
	public void Apply(World world, in SpawnEntityCommand command)
	{
		var blueprint = BlueprintManager.GetBlueprint(command.Definition);
		var entity = blueprint.Create(world);
		entity.Set(command.Transform);
		entity.Set(new OwnerComponent(command.PlayerId));
		var unitId = UnitRegistry.GetOrCreate(world).Register(entity);
		blueprint.InvokeSpawnCallbacks(world, entity, unitId);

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
