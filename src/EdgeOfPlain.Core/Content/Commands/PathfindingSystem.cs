using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Commands;

public sealed class PathfindingSystem : ICommandApplier<WaypointCommand>
{
	public void Apply(World world, in WaypointCommand command)
	{
		var pathfinding = WorldPathfinding.TryGet(world);
		if (pathfinding is null) return;

		var units = UnitRegistry.GetOrCreate(world);

		switch (command.Target)
		{
			case GroundTarget ground:
			{
				var goal = pathfinding.Map.WorldToTile(ground.Position);

				foreach (var id in command.Units.Units)
				{
					if (units.TryResolve(world, id, out var entity) && CanCommand(command, entity))
						ComputePath(world, new EntityHandle(entity), (goal.X, goal.Y), true);
				}

				break;
			}
			case UnitTarget target when units.TryResolve(world, target.Unit, out var targetEntity):
			{
				var goal = pathfinding.Map.WorldToTile(targetEntity.Get<TransformComponent>().Position);

				foreach (var id in command.Units.Units)
				{
					if (units.TryResolve(world, id, out var entity) && CanCommand(command, entity))
						ComputePath(world, new EntityHandle(entity), (goal.X, goal.Y), true);
				}

				break;
			}
		}
	}

	private static bool CanCommand(in WaypointCommand command, Entity entity) =>
		command.PlayerId < 0 ||
		entity.TryGet<OwnerComponent>(out var owner) && owner.PlayerId == command.PlayerId;

	public void ComputePath(World world, EntityHandle handle)
	{
		var pathfinding = WorldPathfinding.TryGet(world);
		if (pathfinding is null || !pathfinding.HasPath(handle)) return;

		var (x, y) = FlowField.Unpack(pathfinding.Paths[handle].TargetTile);
		ComputePath(world, handle, (x, y), false);
	}

	private void ComputePath(World world, EntityHandle handle, (int X, int Y) goalTile, bool fresh)
	{
		var pathfinding = WorldPathfinding.TryGet(world);
		if (pathfinding is null) return;

		var entity = handle.Value;
		if (!entity.IsAlive()) return;

		var move = entity.Get<MoveTypeComponent>();
		var hasCollision = entity.TryGet<CollisionComponent>(out var collision) && collision.EnableCollision;
		var radius = hasCollision ? Math.Max(0, collision.Radius) : 0;
		var clamped = pathfinding.ClampGoal(goalTile, move.Type, radius, hasCollision);
		if (pathfinding.Cost(clamped.X, clamped.Y, move.Type, radius, hasCollision) <= 0)
		{
			pathfinding.ClearPath(handle);
			return;
		}
		var packed = FlowField.Pack(clamped.X, clamped.Y);
		var field = pathfinding.Fields.GetOrCreate(packed, move.Type, radius, hasCollision);

		var position = entity.Get<TransformComponent>().Position;
		var tile = pathfinding.Map.WorldToTile(position);
		var waypoints = BuildPath(field, pathfinding, position, tile.X, tile.Y, move.Type, hasCollision);

		if (fresh || !pathfinding.HasPath(handle))
			pathfinding.SetPath(handle, waypoints, packed);
		else
			pathfinding.Repath(handle, waypoints);
	}

	private static List<Vector2d> BuildPath(
		FlowField field,
		WorldPathfinding pathfinding,
		Vector2d startPosition,
		int startX,
		int startY,
		PassageMask mask,
		bool enableCollision)
	{
		var map = pathfinding.Map;
		var waypoints = new List<Vector2d>();
		var (x, y) = (startX, startY);
		var (goalX, goalY) = FlowField.Unpack(field.GoalTile);

		if (!(x == goalX && y == goalY) && field.Next(x, y) is null)
		{
			var bestDistSq = Fixed64.MaxValue;
			var bestFieldDist = Fixed64.MaxValue;
			(int X, int Y)? fallback = null;

			for (var dy = -1; dy <= 1; dy++)
			for (var dx = -1; dx <= 1; dx++)
			{
				if (dx == 0 && dy == 0) continue;

				var nx = x + dx;
				var ny = y + dy;
				var fieldDist = field.Distance(nx, ny);
				if (fieldDist >= Fixed64.MaxValue) continue;
				if (!pathfinding.IsTilePassable(nx, ny, mask, enableCollision)) continue;
				if (dx != 0 && dy != 0 &&
				    (!pathfinding.IsTilePassable(x + dx, y, mask, enableCollision) ||
				     !pathfinding.IsTilePassable(x, y + dy, mask, enableCollision)))
					continue;

				var center = map.TileCenter(nx, ny);
				var distSq = startPosition.DistanceSquared(center);
				if (distSq < bestDistSq || distSq == bestDistSq && fieldDist < bestFieldDist)
				{
					bestDistSq = distSq;
					bestFieldDist = fieldDist;
					fallback = (nx, ny);
				}
			}

			if (fallback is null) return waypoints;

			(x, y) = fallback.Value;
			waypoints.Add(map.TileCenter(x, y));
		}

		while (!(x == goalX && y == goalY))
		{
			var next = field.Next(x, y);
			if (next is null) break;

			(x, y) = next.Value;
			waypoints.Add(map.TileCenter(x, y));
		}

		return Compress(waypoints);
	}

	private static List<Vector2d> Compress(List<Vector2d> waypoints)
	{
		var result = new List<Vector2d>(waypoints.Count);

		foreach (var waypoint in waypoints)
		{
			if (result.Count < 2)
			{
				result.Add(waypoint);
				continue;
			}

			var previous = result[^2];
			var current = result[^1];
			var directionA = current - previous;
			var directionB = waypoint - current;

			if (Vector2d.Dot(directionA, directionB) > (Fixed64)0.999 * directionA.Magnitude * directionB.Magnitude)
				result.RemoveAt(result.Count - 1);

			result.Add(waypoint);
		}

		return result;
	}
}