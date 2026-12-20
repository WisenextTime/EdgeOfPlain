using System;
using System.Collections.Generic;
using System.Linq;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class MovementSystemTests : PathSystemTestBase
{
	[Fact]
	public void UnitFollowsWaypointsToGoal()
	{
		var map = PathTestMaps.Build(8, 8, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = FastUnit("u");
		var start = V(16f, 16f);
		var goal = V(7 * 32f + 16f, 7 * 32f + 16f);

		game.Commands.Enqueue(new SpawnEntityCommand(def, new TransformComponent { Position = start }));
		game.Step();

		var entity = SingleEntity(game);
		var handle = new EntityHandle(entity);

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handle),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(goal)));
		game.Step();

		Assert.True(game.Pathfinding.HasPath(handle));

		StepUntilArrived(game, handle);

		Assert.False(game.Pathfinding.HasPath(handle));
		Assert.True(entity.Get<TransformComponent>().Position.Distance(goal) < (Fixed64)32);
	}

	[Fact]
	public void UnitAvoidsOtherUnitsOnThePath()
	{
		var map = PathTestMaps.Build(8, 8, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = FastUnit("u");
		game.Commands.Enqueue(new SpawnEntityCommand(def, new TransformComponent { Position = V(16f, 16f) }));
		game.Commands.Enqueue(new SpawnEntityCommand(
			def,
			new TransformComponent { Position = V(4 * 32f + 16f, 4 * 32f + 16f) }));
		game.Step();

		var a = UnitsNear(game, V(16f, 16f)).Single();
		var b = UnitsNear(game, V(4 * 32f + 16f, 4 * 32f + 16f)).Single();

		var goal = V(7 * 32f + 16f, 7 * 32f + 16f);
		game.Commands.Enqueue(new WaypointCommand(
			game.Select(new EntityHandle(a)),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(goal)));
		game.Step();

		var handle = new EntityHandle(a);
		var minDistance = Fixed64.MaxValue;

		for (var i = 0; i < 300 && game.Pathfinding.HasPath(handle); i++)
		{
			game.Step((Fixed64)0.1);
			minDistance = FixedMath.Min(
				minDistance,
				a.Get<TransformComponent>().Position.Distance(b.Get<TransformComponent>().Position));
		}

		Assert.False(game.Pathfinding.HasPath(handle));
		Assert.True(minDistance > (Fixed64)8);
	}

	[Fact]
	public void AlignBeforeTurnRotatesInPlaceFirst()
	{
		var map = PathTestMaps.Build(8, 8, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = TestBlueprints.Unit("aligner", alignBeforeTurn: true);
		var start = V(16f, 16f);

		game.Commands.Enqueue(new SpawnEntityCommand(
			def,
			new TransformComponent { Position = start, Rotation = (Fixed64)MathF.PI }));
		game.Step();

		var entity = SingleEntity(game);
		var handle = new EntityHandle(entity);

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handle),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(V(7 * 32f + 16f, 7 * 32f + 16f))));
		game.Step();

		game.Step((Fixed64)0.1);

		var transform = entity.Get<TransformComponent>();
		Assert.Equal(start, transform.Position);
		Assert.NotEqual((Fixed64)MathF.PI, transform.Rotation);
	}

	[Fact]
	public void ContinuousSteeringMovesWhileTurning()
	{
		var map = PathTestMaps.Build(8, 8, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = TestBlueprints.Unit("au", moveType: PassageMask.Air);
		var start = V(16f, 16f);

		game.Commands.Enqueue(new SpawnEntityCommand(
			def,
			new TransformComponent { Position = start, Rotation = (Fixed64)(MathF.PI / 2) }));
		game.Step();

		var entity = SingleEntity(game);
		var handle = new EntityHandle(entity);

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handle),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(V(7 * 32f + 16f, 7 * 32f + 16f))));
		game.Step();

		game.Step((Fixed64)0.1);

		var transform = entity.Get<TransformComponent>();
		Assert.NotEqual(start, transform.Position);
	}

	[Fact]
	public void TurnRateSurvivesInPlaceAlignment()
	{
		var map = PathTestMaps.Build(8, 8, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = TestBlueprints.Unit("turner", alignBeforeTurn: true);
		game.Commands.Enqueue(new SpawnEntityCommand(
			def,
			new TransformComponent { Position = V(16f, 16f), Rotation = (Fixed64)MathF.PI }));
		game.Step();

		var entity = SingleEntity(game);
		var handle = new EntityHandle(entity);

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handle),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(V(7 * 32f + 16f, 7 * 32f + 16f))));
		game.Step();

		for (var i = 0; i < 4; i++)
		{
			game.Step((Fixed64)0.1);
		}

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handle),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(V(16f, 7 * 32f + 16f))));
		game.Step();
		game.Step((Fixed64)0.1);

		var rotation = entity.Get<TransformComponent>().Rotation;
		Assert.True(rotation > (Fixed64)0.5, $"Rotation {rotation} should keep full turn rate after alignment.");
	}

	[Fact]
	public void UnitArrivesWithVelocityZeroed()
	{
		var map = PathTestMaps.Build(8, 8, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = FastUnit("u");
		game.Commands.Enqueue(new SpawnEntityCommand(def, new TransformComponent { Position = V(16f, 16f) }));
		game.Step();

		var entity = SingleEntity(game);
		var handle = new EntityHandle(entity);

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handle),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(V(7 * 32f + 16f, 7 * 32f + 16f))));
		game.Step();

		StepUntilArrived(game, handle);

		Assert.False(game.Pathfinding.HasPath(handle));
		Assert.Equal(Fixed64.Zero, entity.Get<VelocityComponent>().Velocity);
	}

	[Fact]
	public void ZeroAccelerationReachesMaxVelocityImmediately()
	{
		var map = PathTestMaps.Build(8, 8, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = TestBlueprints.Unit(
			"instant",
			maxVelocity: 60,
			acceleration: 0,
			rotationalVelocity: 10);
		game.Commands.Enqueue(new SpawnEntityCommand(def, new TransformComponent { Position = V(16f, 16f) }));
		game.Step();

		var entity = SingleEntity(game);
		var handle = new EntityHandle(entity);

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handle),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(V(7 * 32f + 16f, 7 * 32f + 16f))));
		game.Step();

		game.Step((Fixed64)0.1);

		var velocity = entity.Get<VelocityComponent>();
		Assert.Equal(velocity.MaxVelocity, velocity.Velocity);
	}

	[Fact]
	public void DenseQueueDoesNotCircleForever()
	{
		var map = PathTestMaps.Build(16, 16, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = FastUnit("u");
		var goal = V(15 * 32f + 16f, 15 * 32f + 16f);

		const int cols = 6;

		for (var row = 0; row < cols; row++)
		for (var col = 0; col < cols; col++)
		{
			game.Commands.Enqueue(new SpawnEntityCommand(
				def,
				new TransformComponent { Position = V(col * 32f + 16f, row * 32f + 16f) }));
		}

		game.Step();

		var description = new QueryDescription().WithAll<TransformComponent>();
		var handles = new List<EntityHandle>();
		game.World.Query(description, (Entity entity, ref TransformComponent _) => handles.Add(new EntityHandle(entity)));

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handles.ToArray()),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(goal)));
		game.Step();

		for (var i = 0; i < 900 && handles.Any(handle => game.Pathfinding.HasPath(handle)); i++)
		{
			game.Step((Fixed64)0.1);
		}

		Assert.All(handles, handle => Assert.False(game.Pathfinding.HasPath(handle)));
	}

	[Fact]
	public void ComputePathRecomputesAfterOccupancyChange()
	{
		var map = PathTestMaps.Build(8, 8, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = FastUnit("u");
		game.Commands.Enqueue(new SpawnEntityCommand(def, new TransformComponent { Position = V(16f, 16f) }));
		game.Step();

		var entity = SingleEntity(game);
		var handle = new EntityHandle(entity);

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handle),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(V(7 * 32f + 16f, 7 * 32f + 16f))));
		game.Step();

		Assert.True(game.Pathfinding.HasPath(handle));

		var blocked = V(3 * 32f + 16f, 3 * 32f + 16f);
		game.Commands.Enqueue(new SpawnEntityCommand(
			TestBlueprints.Building("tower", maxHealth: 100, collision: new Footprint(0, 0, 0, 0)),
			new TransformComponent { Position = blocked }));
		game.Step();

		game.Pathfinding.ComputePath(handle);

		var path = game.Pathfinding.Paths[handle];
		Assert.NotEmpty(path.Waypoints);
		Assert.DoesNotContain(blocked, path.Waypoints);
	}

	[Fact]
	public void CrowdPushedAlongThinWallNeverPenetratesOrCrosses()
	{
		// 1-tile vertical cliff wall at x = 6; 2-tile corridor at x = 4..5
		var map = PathTestMaps.Build(12, 12,
			(x, _) => x == 6 || x == 3 ? PathTestMaps.CliffKind : PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = FastUnit("u");
		var goal = map.TileCenter(4, 10);
		var handles = new List<EntityHandle>();

		for (var row = 1; row <= 6; row++)
		for (var col = 4; col <= 5; col++)
		{
			game.Commands.Enqueue(new SpawnEntityCommand(
				def,
				new TransformComponent { Position = map.TileCenter(col, row) }));
		}
		game.Step();

		var description = new QueryDescription().WithAll<TransformComponent, VelocityComponent>();
		game.World.Query(description, (Entity entity, ref TransformComponent _, ref VelocityComponent _) =>
			handles.Add(new EntityHandle(entity)));
		Assert.Equal(12, handles.Count);

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handles.ToArray()),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(goal)));
		game.Step();

		for (var tick = 0; tick < 200; tick++)
		{
			game.Step((Fixed64)0.1);
			foreach (var handle in handles)
			{
				var pos = handle.Value.Get<TransformComponent>().Position;
				Assert.False(
					game.Pathfinding.OverlapsBlockedTile(pos, PassageMask.Ground, def.Radius),
					$"Tick {tick}: unit at {pos} overlapped a cliff wall.");
				Assert.True(pos.X > (Fixed64)(4 * 32) && pos.X < (Fixed64)(6 * 32),
					$"Tick {tick}: unit at {pos} escaped the walled corridor.");
			}
		}
	}

	[Fact]
	public void OpposingCrowdsInWalledCorridorNeverPenetrateWalls()
	{
		// Narrow 2-tile horizontal corridor at y = 4..5 bounded by cliffs at y = 3 and y = 6
		var map = PathTestMaps.Build(16, 10,
			(_, y) => y is 3 or 6 ? PathTestMaps.CliffKind : PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = FastUnit("u");
		var leftHandles = new List<EntityHandle>();
		var rightHandles = new List<EntityHandle>();

		for (var col = 1; col <= 3; col++)
		for (var row = 4; row <= 5; row++)
		{
			game.Commands.Enqueue(new SpawnEntityCommand(
				def,
				new TransformComponent { Position = map.TileCenter(col, row) }));
		}
		for (var col = 12; col <= 14; col++)
		for (var row = 4; row <= 5; row++)
		{
			game.Commands.Enqueue(new SpawnEntityCommand(
				def,
				new TransformComponent { Position = map.TileCenter(col, row) }));
		}
		game.Step();

		var description = new QueryDescription().WithAll<TransformComponent, VelocityComponent>();
		game.World.Query(description, (Entity entity, ref TransformComponent t, ref VelocityComponent _) =>
		{
			var handle = new EntityHandle(entity);
			if (t.Position.X < (Fixed64)(8 * 32)) leftHandles.Add(handle);
			else rightHandles.Add(handle);
		});

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(leftHandles.ToArray()),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(map.TileCenter(14, 4))));
		game.Commands.Enqueue(new WaypointCommand(
			game.Select(rightHandles.ToArray()),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(map.TileCenter(1, 5))));
		game.Step();

		var all = leftHandles.Concat(rightHandles).ToList();
		for (var tick = 0; tick < 200; tick++)
		{
			game.Step((Fixed64)0.1);
			foreach (var handle in all)
			{
				var pos = handle.Value.Get<TransformComponent>().Position;
				Assert.False(
					game.Pathfinding.OverlapsBlockedTile(pos, PassageMask.Ground, def.Radius),
					$"Tick {tick}: unit at {pos} overlapped a cliff wall.");
				Assert.True(pos.Y > (Fixed64)(4 * 32) && pos.Y < (Fixed64)(6 * 32),
					$"Tick {tick}: unit at {pos} crossed the corridor wall.");
			}
		}
	}

	[Fact]
	public void MultipleUnitsSqueezeThroughOneTileChokeWithoutWallPenetration()
	{
		// Wall at x = 6 with a single 32px gap at y = 4 (exact fit for radius = 16)
		var map = PathTestMaps.Build(13, 9,
			(x, y) => x == 6 && y != 4 ? PathTestMaps.CliffKind : PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = FastUnit("u");
		def.Radius = 16;
		var goal = map.TileCenter(10, 4);
		var handles = new List<EntityHandle>();

		for (var row = 3; row <= 5; row++)
		for (var col = 2; col <= 3; col++)
		{
			game.Commands.Enqueue(new SpawnEntityCommand(
				def,
				new TransformComponent { Position = map.TileCenter(col, row) }));
		}
		game.Step();

		var description = new QueryDescription().WithAll<TransformComponent, VelocityComponent>();
		game.World.Query(description, (Entity entity, ref TransformComponent _, ref VelocityComponent _) =>
			handles.Add(new EntityHandle(entity)));

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handles.ToArray()),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(goal)));
		game.Step();

		var gapCenterY = map.TileCenter(6, 4).Y;
		var anyPassedThrough = false;

		for (var tick = 0; tick < 300; tick++)
		{
			game.Step((Fixed64)0.1);
			foreach (var handle in handles)
			{
				var pos = handle.Value.Get<TransformComponent>().Position;
				Assert.False(
					game.Pathfinding.OverlapsBlockedTile(pos, PassageMask.Ground, def.Radius),
					$"Tick {tick}: unit at {pos} overlapped wall in choke point.");

				if (pos.X > (Fixed64)(6 * 32) && pos.X < (Fixed64)(7 * 32))
					Assert.True(FixedMath.Abs(pos.Y - gapCenterY) <= (Fixed64)0.1,
						$"Tick {tick}: unit at {pos} passed outside the gap center {gapCenterY}.");

				if (pos.X > (Fixed64)(7 * 32)) anyPassedThrough = true;
			}
		}

		Assert.True(anyPassedThrough, "Expected at least one unit to squeeze cleanly through the 1-tile gap.");
	}

	[Fact]
	public void HighSpeedUnitDoesNotTunnelThroughThinWall()
	{
		var map = PathTestMaps.Build(10, 5,
			(x, _) => x == 5 ? PathTestMaps.CliffKind : PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var def = TestBlueprints.Unit("speedster", maxVelocity: 400, acceleration: 0, rotationalVelocity: 100);
		var start = map.TileCenter(2, 2);
		game.Commands.Enqueue(new SpawnEntityCommand(def, new TransformComponent { Position = start }));
		game.Step();

		var entity = SingleEntity(game);
		var handle = new EntityHandle(entity);
		// Force a direct straight-line waypoint behind the 1-tile wall to test hard swept collision.
		game.Pathfinding.SetPath(handle, [map.TileCenter(8, 2)], FlowField.Pack(8, 2));

		for (var tick = 0; tick < 40; tick++)
		{
			game.Step((Fixed64)0.1);
			var pos = entity.Get<TransformComponent>().Position;
			Assert.False(
				game.Pathfinding.OverlapsBlockedTile(pos, PassageMask.Ground, def.Radius),
				$"Tick {tick}: high-speed unit at {pos} overlapped cliff wall.");
			Assert.True(pos.X <= (Fixed64)(5 * 32 - def.Radius) + (Fixed64)0.02,
				$"Tick {tick}: high-speed unit at {pos} tunneled past the 1-tile wall.");
		}
	}

	[Fact]
	public void CrowdPushedAgainstBuildingNeverPenetratesOccupancy()
	{
		var map = PathTestMaps.Build(12, 12, (_, _) => PathTestMaps.GroundKind, Content);
		using var game = new GameWorld(map, Content);
		RegisterSystems(game);

		var buildingDef = TestBlueprints.Building("fort", maxHealth: 200, collision: new Footprint(0, 0, 0, 0));
		game.Commands.Enqueue(new SpawnEntityCommand(buildingDef, new TransformComponent { Position = map.TileCenter(6, 5) }));

		var unitDef = FastUnit("u");
		var handles = new List<EntityHandle>();
		for (var row = 4; row <= 6; row++)
		for (var col = 2; col <= 4; col++)
		{
			game.Commands.Enqueue(new SpawnEntityCommand(
				unitDef,
				new TransformComponent { Position = map.TileCenter(col, row) }));
		}
		game.Step();

		var description = new QueryDescription().WithAll<TransformComponent, VelocityComponent>();
		game.World.Query(description, (Entity entity, ref TransformComponent _, ref VelocityComponent _) =>
			handles.Add(new EntityHandle(entity)));

		game.Commands.Enqueue(new WaypointCommand(
			game.Select(handles.ToArray()),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(map.TileCenter(10, 5))));
		game.Step();

		for (var tick = 0; tick < 200; tick++)
		{
			game.Step((Fixed64)0.1);
			foreach (var handle in handles)
			{
				var pos = handle.Value.Get<TransformComponent>().Position;
				Assert.False(
					game.Pathfinding.OverlapsBlockedTile(pos, PassageMask.Ground, unitDef.Radius),
					$"Tick {tick}: unit at {pos} penetrated building occupancy.");
			}
		}
	}

	[Fact]
	public void SharedMovementSystemIsolatesStuckStateAcrossWorlds()
	{
		var map = PathTestMaps.Build(8, 8, (x, _) => x == 4 ? PathTestMaps.CliffKind : PathTestMaps.GroundKind, Content);
		using var worldA = new GameWorld(map, Content);
		using var worldB = new GameWorld(map, Content);
		RegisterSystems(worldA);
		worldB.Dispatcher.Register(new SpawnEntityApplier());
		worldB.Dispatcher.Register(new DeleteEntityApplier());
		worldB.Dispatcher.Register(Pathfinding);

		var def = FastUnit("u");
		var start = map.TileCenter(2, 3);
		worldA.Commands.Enqueue(new SpawnEntityCommand(def, new TransformComponent { Position = start }));
		worldB.Commands.Enqueue(new SpawnEntityCommand(def, new TransformComponent { Position = start }));
		worldA.Step();
		worldB.Step();

		var entityA = SingleEntity(worldA);
		var entityB = SingleEntity(worldB);
		var handleA = new EntityHandle(entityA);
		var handleB = new EntityHandle(entityB);

		// Give both entities a blocked target so they accumulate stuck frames independently.
		worldA.Pathfinding.SetPath(handleA, [map.TileCenter(6, 3)], FlowField.Pack(6, 3));
		worldB.Pathfinding.SetPath(handleB, [map.TileCenter(6, 3)], FlowField.Pack(6, 3));

		for (var i = 0; i < 15; i++) worldA.Step((Fixed64)0.1);
		worldB.Step((Fixed64)0.1);

		var stuckA = worldA.Pathfinding.Paths[handleA].StuckFrames;
		var stuckB = worldB.Pathfinding.Paths[handleB].StuckFrames;
		Assert.True(stuckA > stuckB, $"Expected worldA stuck frames ({stuckA}) > worldB ({stuckB}).");
		Assert.True(stuckB <= 2, $"Expected worldB stuck frames ({stuckB}) to be unaffected by worldA.");
	}
}
