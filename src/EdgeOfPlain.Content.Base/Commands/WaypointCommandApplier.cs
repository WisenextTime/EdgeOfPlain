using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Commands;

public sealed class WaypointCommandApplier : ICommandApplier<WaypointCommand>
{
	public void Apply(GameWorld gameWorld, in WaypointCommand command)
	{
		var pathfinding = gameWorld.Pathfinding;
		var world = gameWorld.World;
		var units = gameWorld.Units;

		switch (command.Target)
		{
			case GroundTarget ground:
			{
				var goal = pathfinding.Map.WorldToTile(ground.Position);

				foreach (var id in command.Units.Units)
				{
					if (units.TryResolve(world, id, out var entity) && CanCommand(command, entity))
						pathfinding.ComputePath(new EntityHandle(entity), (goal.X, goal.Y), true);
				}

				break;
			}
			case UnitTarget target when units.TryResolve(world, target.Unit, out var targetEntity):
			{
				var goal = pathfinding.Map.WorldToTile(targetEntity.Get<TransformComponent>().Position);

				foreach (var id in command.Units.Units)
				{
					if (units.TryResolve(world, id, out var entity) && CanCommand(command, entity))
						pathfinding.ComputePath(new EntityHandle(entity), (goal.X, goal.Y), true);
				}

				break;
			}
		}
	}

	private static bool CanCommand(in WaypointCommand command, Entity entity) =>
		command.PlayerId < 0 ||
		entity.TryGet<OwnerComponent>(out var owner) && owner.PlayerId == command.PlayerId;
}
