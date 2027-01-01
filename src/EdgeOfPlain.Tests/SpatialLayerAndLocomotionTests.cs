using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Locomotion;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class SpatialLayerAndLocomotionTests
{
	private static TransformComponent At(int x, int y, Fixed64? rotation = null)
	{
		var pos = new Vector2d((Fixed64)x, (Fixed64)y);
		var rot = rotation ?? Fixed64.Zero;
		return new TransformComponent
		{
			Position = pos,
			PreviousPosition = pos,
			Rotation = rot,
			PreviousRotation = rot,
		};
	}

	private static GameContent CreateFullContent(Action<GameContent>? beforeSeal = null)
	{
		var content = GameContent.CreateDefault();
		content.Commands.RegisterApplier(new WaypointCommandApplier());
		content.Commands.RegisterApplier(new SetLocomotionModeCommandApplier());
		content.Systems.RegisterLifecycleListener(new TurretLifecycleListener());
		content.Systems.RegisterFrameSystem(static _ => new PreviousTransformFrameSystem());
		content.Systems.RegisterFrameSystem(static _ => new LocomotionSystem());
		content.Systems.RegisterFrameSystem(static _ => new AttackOrderSystem());
		content.Systems.RegisterFrameSystem(static _ => new MovementSystem());
		content.Systems.RegisterFrameSystem(static _ => new TurretTransformSystem());
		content.Systems.RegisterFrameSystem(static _ => new UnitSpatialIndexSystem());
		content.Systems.RegisterFrameSystem(static _ => new TurretAimSystem());
		content.Systems.RegisterFrameSystem(static _ => new TurretFireSystem());
		content.Systems.RegisterFrameSystem(static _ => new ProjectileSystem());
		content.Systems.RegisterFrameSystem(static _ => new EffectLifetimeSystem());
		beforeSeal?.Invoke(content);
		TestBlueprints.StageAndSeal(content);
		return content;
	}

	private static EntityDef TurretUnit(string id, params TurretDef[] turrets)
		=> new(id)
		{
			MaxHealth = 200,
			Texture = "turretUnit",
			Radius = 12,
			PlacementMask = PassageMask.Ground,
			Traits =
			[
				new MovementTrait
				{
					MaxVelocity = (Fixed64)60,
					Acceleration = (Fixed64)200,
					RotationalVelocity = (Fixed64)10,
					Passage = PassageMask.Ground,
				},
				new TurretsTrait { Turrets = [.. turrets] },
			],
		};

	private static LocomotionModeDef Mode(
		string id,
		PassageMask passage,
		SpatialLayer layer,
		Fixed64? altitude = null,
		Fixed64? altitudeRate = null,
		bool canMove = true,
		bool requiresClearTile = true,
		bool autoTrackSurfaceLayer = true)
		=> new()
		{
			Id = id,
			Passage = passage,
			Layer = layer,
			TargetAltitude = altitude,
			AltitudeRate = altitudeRate ?? Fixed64.Zero,
			CanMove = canMove,
			RequiresClearTile = requiresClearTile,
			AutoTrackSurfaceLayer = autoTrackSurfaceLayer,
		};

	[Fact]
	public void LayeredOccupancyAndCanPlaceRespectSpatialLayers()
	{
		var content = CreateFullContent();
		var map = PathTestMaps.Build(10, 10, (x, _) => x < 5 ? PathTestMaps.GroundKind : PathTestMaps.WaterKind);
		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, map);

		// Water dock occupying only Water layer on tile (6, 4).
		var dockDef = TestBlueprints.Building(
			"dock",
			placementMask: PassageMask.Water,
			defaultLayer: SpatialLayer.Water,
			occupiedLayers: SpatialLayer.Water,
			radius: 8);
		_ = world.SpawnEntity(dockDef, new TransformComponent { Position = map.TileCenter(6, 4) });

		Assert.True(world.Pathfinding.Occupancy.IsOccupied(6, 4, SpatialLayer.Water));
		Assert.False(world.Pathfinding.Occupancy.IsOccupied(6, 4, SpatialLayer.Underwater));
		Assert.False(world.Pathfinding.Occupancy.IsOccupied(6, 4, SpatialLayer.Air));
		Assert.False(world.Pathfinding.Occupancy.IsOccupied(6, 4, SpatialLayer.Ground));

		// Surface ship is blocked at (6, 4); submarine and aircraft can pass through.
		Assert.Equal(0, world.Pathfinding.Cost(6, 4, PassageMask.Water, SpatialLayer.Water, 0, true));
		Assert.True(world.Pathfinding.Cost(6, 4, PassageMask.Water, SpatialLayer.Underwater, 0, true) > 0);
		Assert.True(world.Pathfinding.Cost(6, 4, PassageMask.Air, SpatialLayer.Air, 0, true) > 0);

		// CanPlace validates both terrain PlacementMask and occupied layer.
		Assert.False(world.Pathfinding.CanPlace(2, 4, default, PassageMask.Water, SpatialLayer.Water));
		Assert.False(world.Pathfinding.CanPlace(6, 4, default, PassageMask.Water, SpatialLayer.Water));
		Assert.True(world.Pathfinding.CanPlace(7, 4, default, PassageMask.Water, SpatialLayer.Water));
		Assert.True(world.Pathfinding.CanPlace(6, 4, default, PassageMask.Water, SpatialLayer.Underwater));

		// Changing EntityDef.PlacementMask does NOT affect runtime spatial layer or navigation mask.
		var def = new EntityDef("decoupled")
		{
			MaxHealth = 50,
			Texture = "unit",
			PlacementMask = PassageMask.Water,
			Traits =
			[
				new MovementTrait
				{
					MaxVelocity = (Fixed64)40,
					RotationalVelocity = (Fixed64)5,
					Passage = PassageMask.Ground,
				},
			],
		};
		var entity = world.SpawnEntity(def, new TransformComponent { Position = map.TileCenter(2, 4) });
		Assert.Equal(PassageMask.Ground, entity.Get<NavigationMaskComponent>().ActivePassage);
		Assert.Equal(SpatialLayer.Ground, entity.Get<SpatialLayerComponent>().CurrentLayer);
	}

	[Fact]
	public void TurretAndProjectileRejectDisjointTargetLayers()
	{
		var content = GameContent.CreateDefault();
		TestBlueprints.StageAndSeal(content);

		var badUnit = TurretUnit("bad", new TurretDef
		{
			Range = (Fixed64)100,
			Delay = (Fixed64)1,
			TargetLayers = SpatialLayer.Air,
			Projectile = new ProjectileDef
			{
				DirectDamage = 10,
				TargetLayers = SpatialLayer.Ground,
			},
		});

		using var world = World.Create();
		Assert.Throws<InvalidOperationException>(() => content.Blueprints.Create(world, badUnit));
	}

	[Fact]
	public void DualPurposeBulletFiringAtAirIsNotBlockedByGroundButIsBlockedByAir()
	{
		var content = CreateFullContent();
		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(20, 20), content));
		core.SetPlayerTeam(1, 1);
		core.SetPlayerTeam(2, 2);

		var shooterDef = TurretUnit("aaDual", new TurretDef
		{
			Range = (Fixed64)300,
			TurnSpeed = (Fixed64)100,
			Delay = (Fixed64)10,
			TargetLayers = SpatialLayer.Surface | SpatialLayer.Air,
			Projectile = new ProjectileDef
			{
				DirectDamage = 25,
				Delivery = new FlightDeliveryDef
				{
					Speed = (Fixed64)500,
					Lifetime = (Fixed64)2,
					HitRadius = (Fixed64)4,
					CollideAlongPath = true,
				},
			},
		});

		var shooter = world.SpawnEntity(shooterDef, At(100, 100), ownerPlayerId: 1);
		var groundBlocker = world.SpawnEntity(
			TestBlueprints.Unit("groundBlocker", maxHealth: 100, radius: 14, moveType: PassageMask.Ground),
			At(160, 100), ownerPlayerId: 2);
		var airTarget = world.SpawnEntity(
			TestBlueprints.Unit("airTarget", maxHealth: 100, radius: 14, moveType: PassageMask.Air, enableCollision: false),
			At(260, 100), ownerPlayerId: 2);

		Assert.True(world.Units.TryGet(shooter, out var shooterId));
		Assert.True(world.Units.TryGet(airTarget, out var airTargetId));

		// Explicitly order shooter to attack the Air target behind groundBlocker.
		core.Enqueue(new WaypointCommand(
			new UnitGroup([shooterId]),
			WaypointType.Attack,
			WaypointAddType.Replace,
			new UnitTarget(airTargetId)) { WorldKey = WorldKey.Primary, PlayerId = 1 });

		// Apply command without advancing weapon firing before the order is in place.
		world.ApplyCommands();

		for (var i = 0; i < 6; i++)
			core.Step((Fixed64)0.1);

		// Ground unit in front MUST NOT block the anti-air shot.
		Assert.Equal(100, groundBlocker.Get<HealthComponent>().Health);
		Assert.Equal(75, airTarget.Get<HealthComponent>().Health);

		// Now place another Air unit between shooter and airTarget, and fire again.
		using var core2 = new GameCore(content);
		var world2 = core2.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(20, 20), content));
		core2.SetPlayerTeam(1, 1);
		core2.SetPlayerTeam(2, 2);

		var shooter2 = world2.SpawnEntity(shooterDef, At(100, 100), ownerPlayerId: 1);
		var airBlocker = world2.SpawnEntity(
			TestBlueprints.Unit("airBlocker", maxHealth: 100, radius: 14, moveType: PassageMask.Air, enableCollision: false),
			At(180, 100), ownerPlayerId: 2);
		var airTarget2 = world2.SpawnEntity(
			TestBlueprints.Unit("airTarget2", maxHealth: 100, radius: 14, moveType: PassageMask.Air, enableCollision: false),
			At(260, 100), ownerPlayerId: 2);

		Assert.True(world2.Units.TryGet(shooter2, out var shooter2Id));
		Assert.True(world2.Units.TryGet(airTarget2, out var airTarget2Id));

		core2.Enqueue(new WaypointCommand(
			new UnitGroup([shooter2Id]),
			WaypointType.Attack,
			WaypointAddType.Replace,
			new UnitTarget(airTarget2Id)) { WorldKey = WorldKey.Primary, PlayerId = 1 });

		world2.ApplyCommands();

		for (var i = 0; i < 6; i++)
			core2.Step((Fixed64)0.1);

		// Air unit in front MUST block the anti-air shot.
		Assert.Equal(75, airBlocker.Get<HealthComponent>().Health);
		Assert.Equal(100, airTarget2.Get<HealthComponent>().Health);
	}

	[Fact]
	public void AllowedHostLayersAndMissileDropLockOnLayerChange()
	{
		var content = CreateFullContent();
		var map = PathTestMaps.Build(16, 16, (_, _) => PathTestMaps.WaterKind);
		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, map);
		core.SetPlayerTeam(1, 1);
		core.SetPlayerTeam(2, 2);

		var subDef = new EntityDef("sub")
		{
			MaxHealth = 100,
			Texture = "sub",
			PlacementMask = PassageMask.Water,
			Radius = 12,
			Traits =
			[
				new MovementTrait
				{
					MaxVelocity = (Fixed64)40,
					RotationalVelocity = (Fixed64)10,
					InitialMode = "surfaced",
					Modes =
					[
						Mode("surfaced", PassageMask.Water, SpatialLayer.Water, altitude: Fixed64.Zero, altitudeRate: Fixed64.Zero),
						Mode("submerged", PassageMask.Water, SpatialLayer.Underwater, altitude: -Fixed64.One, altitudeRate: Fixed64.Zero),
					],
				},
				new TurretsTrait
				{
					Turrets =
					[
						new TurretDef
						{
							Range = (Fixed64)200,
							TurnSpeed = (Fixed64)100,
							Delay = (Fixed64)5,
							TargetLayers = SpatialLayer.Surface,
							AllowedHostLayers = SpatialLayer.Water,
							Projectile = new ProjectileDef
							{
								DirectDamage = 20,
								Delivery = new FlightDeliveryDef { Speed = (Fixed64)400, Lifetime = (Fixed64)2, HitRadius = (Fixed64)4 },
							},
						},
						new TurretDef
						{
							Range = (Fixed64)200,
							TurnSpeed = (Fixed64)100,
							Delay = (Fixed64)5,
							TargetLayers = SpatialLayer.Naval,
							AllowedHostLayers = SpatialLayer.Naval,
							Projectile = new ProjectileDef
							{
								DirectDamage = 30,
								Delivery = new FlightDeliveryDef
								{
									Speed = (Fixed64)200,
									TurnSpeed = (Fixed64)10,
									Lifetime = (Fixed64)3,
									HitRadius = (Fixed64)4,
									CollideAlongPath = false,
								},
							},
						},
					],
				},
			],
		};

		var sub = world.SpawnEntity(subDef, At(100, 100), ownerPlayerId: 1);
		var enemyShip = world.SpawnEntity(
			TestBlueprints.Unit("ship", maxHealth: 200, moveType: PassageMask.Water, defaultLayer: SpatialLayer.Water, radius: 12),
			At(200, 100), ownerPlayerId: 2);

		Assert.True(world.Units.TryGet(sub, out var subId));
		Assert.True(world.Units.TryGet(enemyShip, out var shipId));

		// Submerge sub: deck gun (AllowedHostLayers = Water) must NOT fire; torpedo (Naval) DOES fire.
		core.Enqueue(new SetLocomotionModeCommand(new UnitGroup([subId]), 1) { WorldKey = WorldKey.Primary, PlayerId = 1 });
		world.ApplyCommands();
		for (var i = 0; i < 10; i++)
			core.Step((Fixed64)0.1);

		Assert.Equal(SpatialLayer.Underwater, sub.Get<SpatialLayerComponent>().CurrentLayer);
		Assert.Equal(170, enemyShip.Get<HealthComponent>().Health);

		// Homing anti-surface missile drops lock when enemy submerges.
		var content2 = CreateFullContent();
		using var core2 = new GameCore(content2);
		var world2 = core2.CreateWorld(WorldKey.Primary, map);
		core2.SetPlayerTeam(1, 1);
		core2.SetPlayerTeam(2, 2);

		var enemySub = world2.SpawnEntity(subDef, At(250, 100), ownerPlayerId: 2);
		Assert.True(world2.Units.TryGet(enemySub, out var enemySubId));

		var catalog = content2.GetOrAddExtension(static () => new ProjectileCatalog());
		var missileId = catalog.Register("test:antiSurfaceMissile", new ProjectileDef
		{
			DirectDamage = 40,
			TargetLayers = SpatialLayer.Surface,
			Delivery = new FlightDeliveryDef
			{
				Speed = (Fixed64)100,
				TurnSpeed = (Fixed64)20,
				Lifetime = (Fixed64)5,
				HitRadius = (Fixed64)4,
				CollideAlongPath = false,
			},
		});
		var missileEntity = catalog.Get(missileId).CreateFlightEntity(
			world2.World,
			new Vector2d((Fixed64)100, (Fixed64)100),
			Fixed64.Zero,
			ownerPlayerId: 1,
			sourceUnitId: UnitId.Invalid,
			ProjectileTarget.FromUnit(enemySubId, new Vector2d((Fixed64)250, (Fixed64)100)),
			world2.AllocateSimulationId());

		// Enemy sub dives on tick 1 -> missile should drop lock and deal no damage.
		core2.Enqueue(new SetLocomotionModeCommand(new UnitGroup([enemySubId]), 1) { WorldKey = WorldKey.Primary, PlayerId = 2 });
		world2.ApplyCommands();
		for (var i = 0; i < 30; i++)
			core2.Step((Fixed64)0.1);

		Assert.Equal(100, enemySub.Get<HealthComponent>().Health);
		if (world2.World.IsAlive(missileEntity))
			Assert.Equal(ProjectileTargetKind.None, missileEntity.Get<ProjectileComponent>().Target.Kind);
	}

	[Fact]
	public void AttackOrderIgnoresUnattackableLayerAndCancelsWhenTargetChangesLayer()
	{
		GameMap map = null!;
		var content = CreateFullContent(c =>
			map = PathTestMaps.Build(20, 20, (_, _) => PathTestMaps.GroundKind, c));
		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, map);
		core.SetPlayerTeam(1, 1);
		core.SetPlayerTeam(2, 2);

		var groundTankDef = TurretUnit("tank", new TurretDef
		{
			Range = (Fixed64)100,
			TurnSpeed = (Fixed64)10,
			Delay = (Fixed64)1,
			TargetLayers = SpatialLayer.Surface,
			Projectile = new ProjectileDef { DirectDamage = 10 },
		});

		var aircraftDef = TestBlueprints.Unit(
			"vtol",
			maxHealth: 100,
			radius: 12,
			initialMode: "landed",
			modes:
			[
				Mode("landed", PassageMask.Ground, SpatialLayer.Ground, altitude: Fixed64.Zero, altitudeRate: Fixed64.Zero, canMove: false),
				Mode("flying", PassageMask.Air, SpatialLayer.Air, altitude: Fixed64.One, altitudeRate: Fixed64.Zero, canMove: true),
			]);

		var tankPos = map.TileCenter(2, 2);
		var vtolPos = map.TileCenter(10, 2);
		var tank = world.SpawnEntity(groundTankDef, new TransformComponent { Position = tankPos, PreviousPosition = tankPos }, ownerPlayerId: 1);
		var vtol = world.SpawnEntity(aircraftDef, new TransformComponent { Position = vtolPos, PreviousPosition = vtolPos }, ownerPlayerId: 2);
		Assert.True(world.Units.TryGet(tank, out var tankId));
		Assert.True(world.Units.TryGet(vtol, out var vtolId));

		// Landed aircraft can be ordered to attack -> tank starts chasing.
		core.Enqueue(new WaypointCommand(
			new UnitGroup([tankId]),
			WaypointType.Attack,
			WaypointAddType.Replace,
			new UnitTarget(vtolId)) { WorldKey = WorldKey.Primary, PlayerId = 1 });
		core.Step((Fixed64)0.1);
		Assert.True(tank.Has<CombatOrderComponent>());
		Assert.Equal(CombatOrderKind.AttackUnit, tank.Get<CombatOrderComponent>().Kind);

		// Aircraft takes off -> tank cancels chase order and clears path.
		core.Enqueue(new SetLocomotionModeCommand(new UnitGroup([vtolId]), 1) { WorldKey = WorldKey.Primary, PlayerId = 2 });
		core.Step((Fixed64)0.1); // command applied at end of tick
		core.Step((Fixed64)0.1); // locomotion + attack order see Air layer
		Assert.Equal(SpatialLayer.Air, vtol.Get<SpatialLayerComponent>().CurrentLayer);
		Assert.Equal(CombatOrderKind.None, tank.Get<CombatOrderComponent>().Kind);
		Assert.False(world.Pathfinding.HasPath(new EntityHandle(tank)));

		// Re-issuing attack order on flying aircraft is ignored.
		core.Enqueue(new WaypointCommand(
			new UnitGroup([tankId]),
			WaypointType.Attack,
			WaypointAddType.Replace,
			new UnitTarget(vtolId)) { WorldKey = WorldKey.Primary, PlayerId = 1 });
		core.Step((Fixed64)0.1);
		Assert.Equal(CombatOrderKind.None, tank.Get<CombatOrderComponent>().Kind);
	}

	[Fact]
	public async Task AircraftTransitionRefusesBlockedTileAndSnapshotMidTransitionMatchesHash()
	{
		GameMap map = null!;
		var content = CreateFullContent(c =>
			map = PathTestMaps.Build(12, 12, (x, _) => x < 6 ? PathTestMaps.GroundKind : PathTestMaps.WaterKind, c));
		using var source = new GameCore(content);
		var sourceWorld = source.CreateWorld(WorldKey.Primary, map);

		var vtolDef = TestBlueprints.Unit(
			"vtol",
			maxHealth: 100,
			radius: 10,
			initialMode: "flying",
			modes:
			[
				Mode("landed", PassageMask.Ground, SpatialLayer.Ground, altitude: Fixed64.Zero, altitudeRate: (Fixed64)2, canMove: false),
				Mode("flying", PassageMask.Air, SpatialLayer.Air, altitude: Fixed64.One, altitudeRate: (Fixed64)2, canMove: true),
			]);

		// Over water: landing must be refused.
		var overWater = sourceWorld.SpawnEntity(vtolDef, new TransformComponent { Position = map.TileCenter(8, 4) });
		Assert.True(sourceWorld.Units.TryGet(overWater, out var overWaterId));
		source.Enqueue(new SetLocomotionModeCommand(new UnitGroup([overWaterId]), 0) { WorldKey = WorldKey.Primary });
		source.Step((Fixed64)0.1); // command applied
		source.Step((Fixed64)0.1); // locomotion rejects landing over water
		Assert.Equal(1, overWater.Get<LocomotionStateComponent>().TargetMode);
		Assert.Equal(SpatialLayer.Air, overWater.Get<SpatialLayerComponent>().CurrentLayer);

		// Over clear ground: starts descending gradually; snapshot mid-transition.
		var overGround = sourceWorld.SpawnEntity(vtolDef, new TransformComponent { Position = map.TileCenter(2, 4) });
		Assert.True(sourceWorld.Units.TryGet(overGround, out var overGroundId));
		source.Enqueue(new SetLocomotionModeCommand(new UnitGroup([overGroundId]), 0) { WorldKey = WorldKey.Primary });
		sourceWorld.ApplyCommands();
		source.Step((Fixed64)0.1);
		source.Step((Fixed64)0.1);

		var midAlt = overGround.Get<SpatialLayerComponent>().Altitude;
		Assert.True(midAlt > Fixed64.Zero && midAlt < Fixed64.One);
		Assert.Equal(SpatialLayer.Air, overGround.Get<SpatialLayerComponent>().CurrentLayer);

		source.Pause();
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, content, TestContext.Current.CancellationToken);

		using var target = new GameCore(content);
		target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Equal(GameSnapshot.ComputeStateHash(source), GameSnapshot.ComputeStateHash(target));

		source.Resume();
		target.Resume();
		for (var i = 0; i < 6; i++)
		{
			source.Step((Fixed64)0.1);
			target.Step((Fixed64)0.1);
		}

		Assert.Equal(SpatialLayer.Ground, overGround.Get<SpatialLayerComponent>().CurrentLayer);
		Assert.Equal(Fixed64.Zero, overGround.Get<SpatialLayerComponent>().Altitude);
		Assert.False(overGround.Get<NavigationMaskComponent>().CanMove);
		Assert.Equal(GameSnapshot.ComputeStateHash(source), GameSnapshot.ComputeStateHash(target));
	}

	[Fact]
	public void SubmarineSubmergedPassesThroughShipAndAmphibiousTracksShoreline()
	{
		var content = CreateFullContent();
		var map = PathTestMaps.Build(12, 12, (x, _) => x < 6 ? PathTestMaps.GroundKind : PathTestMaps.WaterKind);
		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, map);

		var subDef = TestBlueprints.Unit(
			"sub",
			radius: 14,
			initialMode: "submerged",
			modes:
			[
				Mode("surfaced", PassageMask.Water, SpatialLayer.Water, altitude: Fixed64.Zero, altitudeRate: Fixed64.Zero),
				Mode("submerged", PassageMask.Water, SpatialLayer.Underwater, altitude: -Fixed64.One, altitudeRate: Fixed64.Zero),
			]);
		var shipDef = TestBlueprints.Unit("ship", moveType: PassageMask.Water, defaultLayer: SpatialLayer.Water, radius: 14);

		var pos = map.TileCenter(8, 5);
		var sub = world.SpawnEntity(subDef, new TransformComponent { Position = pos });
		var ship = world.SpawnEntity(shipDef, new TransformComponent { Position = pos });
		world.Pathfinding.ComputePath(new EntityHandle(sub), (9, 5), true);

		// Submerged sub does not collide with surface ship -> ship stays put.
		core.Step((Fixed64)0.1);
		Assert.Equal(pos, ship.Get<TransformComponent>().Position);

		// Surface sub -> now shares Water layer with ship and separates.
		Assert.True(world.Units.TryGet(sub, out var subId));
		core.Enqueue(new SetLocomotionModeCommand(new UnitGroup([subId]), 0) { WorldKey = WorldKey.Primary });
		core.Step((Fixed64)0.1);
		core.Step((Fixed64)0.1);
		Assert.Equal(SpatialLayer.Water, sub.Get<SpatialLayerComponent>().CurrentLayer);
		Assert.NotEqual(sub.Get<TransformComponent>().Position, ship.Get<TransformComponent>().Position);

		// Amphibious unit switches Ground -> Water when crossing shoreline.
		var amphibDef = TestBlueprints.Unit(
			"amphib",
			maxVelocity: 120,
			acceleration: 500,
			rotationalVelocity: 20,
			moveType: PassageMask.Ground | PassageMask.Water,
			radius: 10);
		var amphib = world.SpawnEntity(amphibDef, new TransformComponent { Position = map.TileCenter(5, 2) });
		Assert.Equal(SpatialLayer.Ground, amphib.Get<SpatialLayerComponent>().CurrentLayer);

		world.Pathfinding.ComputePath(new EntityHandle(amphib), (7, 2), true);
		for (var i = 0; i < 15; i++)
			core.Step((Fixed64)0.1);

		Assert.Equal(SpatialLayer.Water, amphib.Get<SpatialLayerComponent>().CurrentLayer);
	}

	[Fact]
	public void TurretTargetLayersSelectSurfaceAirUnderwaterAndNavalAccurately()
	{
		var content = CreateFullContent();
		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(20, 20), content));
		core.SetPlayerTeam(1, 1);
		core.SetPlayerTeam(2, 2);

		var groundTarget = world.SpawnEntity(TestBlueprints.Unit("groundT", maxHealth: 100, moveType: PassageMask.Ground), At(160, 100), ownerPlayerId: 2);
		var waterTarget = world.SpawnEntity(TestBlueprints.Unit("waterT", maxHealth: 100, moveType: PassageMask.Water, defaultLayer: SpatialLayer.Water), At(160, 100), ownerPlayerId: 2);
		var cliffTarget = world.SpawnEntity(TestBlueprints.Unit("cliffT", maxHealth: 100, moveType: PassageMask.Ground | PassageMask.Cliff, defaultLayer: SpatialLayer.Ground), At(160, 100), ownerPlayerId: 2);
		var landedAir = world.SpawnEntity(
			TestBlueprints.Unit(
				"landedAir",
				maxHealth: 100,
				initialMode: "landed",
				modes:
				[
					Mode("landed", PassageMask.Ground, SpatialLayer.Ground, canMove: false),
					Mode("flying", PassageMask.Air, SpatialLayer.Air, canMove: true),
				]),
			At(160, 100), ownerPlayerId: 2);
		var surfacedSub = world.SpawnEntity(TestBlueprints.Unit("surfacedSub", maxHealth: 100, moveType: PassageMask.Water, defaultLayer: SpatialLayer.Water), At(160, 100), ownerPlayerId: 2);
		var flyingAir = world.SpawnEntity(TestBlueprints.Unit("flyingAir", maxHealth: 100, moveType: PassageMask.Air, defaultLayer: SpatialLayer.Air, enableCollision: false), At(160, 100), ownerPlayerId: 2);
		var submergedSub = world.SpawnEntity(TestBlueprints.Unit("submergedSub", maxHealth: 100, moveType: PassageMask.Water, defaultLayer: SpatialLayer.Underwater), At(160, 100), ownerPlayerId: 2);

		TurretDef MakeBeam(SpatialLayer layers) => new()
		{
			Range = (Fixed64)200,
			TurnSpeed = (Fixed64)100,
			Delay = (Fixed64)5,
			TargetLayers = layers,
			Projectile = new ProjectileDef
			{
				DirectDamage = 10,
				Delivery = new InstantDeliveryDef { BeamWidth = (Fixed64)4, BeamDuration = (Fixed64)0.1 },
			},
		};

		var surfaceTurret = world.SpawnEntity(TurretUnit("surfaceGun", MakeBeam(SpatialLayer.Surface)), At(100, 100), ownerPlayerId: 1);
		var aaTurret = world.SpawnEntity(TurretUnit("aaGun", MakeBeam(SpatialLayer.Air)), At(100, 100), ownerPlayerId: 1);
		var aswTurret = world.SpawnEntity(TurretUnit("aswGun", MakeBeam(SpatialLayer.Underwater)), At(100, 100), ownerPlayerId: 1);
		var torpedoTurret = world.SpawnEntity(TurretUnit("torpedoGun", MakeBeam(SpatialLayer.Naval)), At(100, 100), ownerPlayerId: 1);

		var hierarchy = TurretHierarchy.GetOrCreate(world);
		world.RunFrameSystems((Fixed64)0.1); // update spatial index + aim

		// Verify CombatDamage.CanHitUnit and turret target selection match exact layers.
		var spatial = UnitSpatialIndex.GetOrCreate(world);
		var surfaceFilter = new UnitHitFilter(world, SpatialLayer.Surface, 1, UnitId.Invalid, friendlyFire: false);
		var surfaceHits = new List<SpatialUnitEntry>();
		spatial.QueryCircle(new Vector2d((Fixed64)160, (Fixed64)100), (Fixed64)10, in surfaceFilter, surfaceHits);
		var surfaceEntities = new HashSet<Entity>();
		foreach (var hit in surfaceHits) surfaceEntities.Add(hit.Entity);

		Assert.Contains(groundTarget, surfaceEntities);
		Assert.Contains(waterTarget, surfaceEntities);
		Assert.Contains(cliffTarget, surfaceEntities);
		Assert.Contains(landedAir, surfaceEntities);
		Assert.Contains(surfacedSub, surfaceEntities);
		Assert.DoesNotContain(flyingAir, surfaceEntities);
		Assert.DoesNotContain(submergedSub, surfaceEntities);

		var navalFilter = new UnitHitFilter(world, SpatialLayer.Naval, 1, UnitId.Invalid, friendlyFire: false);
		var navalHits = new List<SpatialUnitEntry>();
		spatial.QueryCircle(new Vector2d((Fixed64)160, (Fixed64)100), (Fixed64)10, in navalFilter, navalHits);
		var navalEntities = new HashSet<Entity>();
		foreach (var hit in navalHits) navalEntities.Add(hit.Entity);

		Assert.Contains(waterTarget, navalEntities);
		Assert.Contains(surfacedSub, navalEntities);
		Assert.Contains(submergedSub, navalEntities);
		Assert.DoesNotContain(groundTarget, navalEntities);
		Assert.DoesNotContain(cliffTarget, navalEntities);
		Assert.DoesNotContain(landedAir, navalEntities);
		Assert.DoesNotContain(flyingAir, navalEntities);

		var aaChild = Assert.Single(hierarchy.GetChildren(world, aaTurret));
		var aswChild = Assert.Single(hierarchy.GetChildren(world, aswTurret));
		var surfaceChild = Assert.Single(hierarchy.GetChildren(world, surfaceTurret));
		var torpedoChild = Assert.Single(hierarchy.GetChildren(world, torpedoTurret));

		Assert.True(world.Units.TryGet(flyingAir, out var flyingAirId));
		Assert.True(world.Units.TryGet(submergedSub, out var submergedSubId));
		Assert.Equal(flyingAirId, aaChild.Get<TurretAimComponent>().Target.Unit);
		Assert.Equal(submergedSubId, aswChild.Get<TurretAimComponent>().Target.Unit);
		Assert.True(surfaceChild.Get<TurretAimComponent>().Target.IsValid);
		Assert.True(torpedoChild.Get<TurretAimComponent>().Target.IsValid);

		// Flying aircraft lands -> AA turret must drop its target.
		var vtolLayer = flyingAir.Get<SpatialLayerComponent>();
		vtolLayer.CurrentLayer = SpatialLayer.Ground;
		vtolLayer.CollisionLayer = SpatialLayer.Ground;
		flyingAir.Set(vtolLayer);

		world.RunFrameSystems((Fixed64)0.1);
		Assert.False(aaChild.Get<TurretAimComponent>().Target.IsValid);
	}

	[Fact]
	public void SpatialLayerFlagsDeserializeFromJsonStrings()
	{
		var content = GameContent.CreateDefault();
		var json = """
		{
			"range": 100,
			"delay": 1,
			"targetLayers": "surface",
			"allowedHostLayers": "ground, water",
			"projectile": {
				"directDamage": 5,
				"targetLayers": "ground, air"
			}
		}
		""";
		var turret = content.Schema.Deserialize<TurretDef>(json);
		Assert.NotNull(turret);
		Assert.Equal(SpatialLayer.Surface, turret.TargetLayers);
		Assert.Equal(SpatialLayer.Ground | SpatialLayer.Water, turret.AllowedHostLayers);
		Assert.Equal(SpatialLayer.Ground | SpatialLayer.Air, turret.Projectile!.TargetLayers);
	}
}
