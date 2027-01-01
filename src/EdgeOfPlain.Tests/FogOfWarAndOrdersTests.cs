using System.Linq;
using System.Threading.Tasks;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods.Loading;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class FogOfWarAndOrdersTests
{
	private static EngineSession LoadBaseSession()
		=> EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
		});

	private static (Arch.Core.Entity Entity, UnitId Id) SpawnUnit(
		GameWorld world, EntityDef def, float x, float y, int ownerPlayerId)
	{
		var pos = new Vector2d((Fixed64)x, (Fixed64)y);
		var entity = world.SpawnEntity(def, new TransformComponent
		{
			Position = pos,
			PreviousPosition = pos,
		}, ownerPlayerId);
		Assert.True(world.Units.TryGet(entity, out var unitId));
		return (entity, unitId);
	}

	private static TurretDef TestTurret(Fixed64 range, Fixed64 delay, int directDamage) => new()
	{
		Range = range,
		Delay = delay,
		TurnSpeed = (Fixed64)10,
		Projectile = new ProjectileDef
		{
			DirectDamage = directDamage,
			Delivery = new InstantDeliveryDef
			{
				BeamWidth = (Fixed64)2,
				BeamDuration = (Fixed64)0.1,
			},
		},
	};

	private static EntityDef CreateVisionUnit()
	{
		var def = TestBlueprints.Unit("testVisionUnit", maxHealth: 100, radius: 10);
		def.Traits.Add(new VisionTrait { Range = (Fixed64)256 });
		return def;
	}

	private static EntityDef CreateTestInfantry()
	{
		var def = TestBlueprints.Unit("testInfantry", maxHealth: 50, maxVelocity: 32, acceleration: 16,
			rotationalVelocity: 5, radius: 10);
		def.Traits.Add(new VisionTrait { Range = (Fixed64)256 });
		def.Traits.Add(new TurretsTrait
		{
			Turrets = [TestTurret((Fixed64)160, (Fixed64)0.1, 2)],
		});
		return def;
	}

	private static EntityDef CreateTestTarget() => new("testTarget")
	{
		MaxHealth = 200,
		Radius = 10,
		Texture = "Textures/Units/Test/test#circle",
	};

	private static EntityDef CreateTestMobileBase()
	{
		var def = TestBlueprints.Unit("testMobileBase", maxHealth: 800, maxVelocity: 18, acceleration: 5,
			rotationalVelocity: 1, alignBeforeTurn: true, radius: 38);
		def.Traits.Add(new VisionTrait { Range = (Fixed64)352 });
		def.Traits.Add(new TurretsTrait
		{
			Turrets =
			[
				new TurretDef
				{
					Offset = new Vector2d((Fixed64)(-16), Fixed64.Zero),
					Range = (Fixed64)280,
					Delay = (Fixed64)0.2,
					TurnSpeed = (Fixed64)10,
					CanFireWhileMoving = true,
					Projectile = new ProjectileDef
					{
						DirectDamage = 1,
						Delivery = new InstantDeliveryDef
						{
							BeamWidth = (Fixed64)2,
							BeamDuration = (Fixed64)0.1,
						},
					},
				},
			],
		});
		return def;
	}

	[Fact]
	public void UnitVisionRevealsTilesTransitionsToExploredAndSharesWithAllies()
	{
		using var session = LoadBaseSession();
		using var core = new GameCore(session.Content)
		{
			Rules = new MatchRules(FogOfWarEnabled: true, SandboxMode: false),
		};
		core.SetPlayerTeam(0, 0);
		core.SetPlayerTeam(1, 0); // ally
		core.SetPlayerTeam(2, 1); // enemy

		var walkableMap = new Map(32, 32);
		walkableMap.Tilesets.Add(new TileSetData { TileSet = "base:tileset/testTile", FirstGid = 1 });
		for (var y = 0; y < 32; y++)
		for (var x = 0; x < 32; x++)
			walkableMap.Tiles[x, y] = 1;

		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(walkableMap, session.Content));
		var fog = FogOfWarService.GetOrCreate(world);
		var infantryDef = CreateVisionUnit();

		var (unit, _) = SpawnUnit(world, infantryDef, 160f, 160f, ownerPlayerId: 0);
		var (_, enemyUnitId) = SpawnUnit(world, infantryDef, 800f, 800f, ownerPlayerId: 2);
		Assert.True(world.Units.TryResolve(world.World, enemyUnitId, out var enemyEntity));

		// Immediately visible on spawn to owner and ally, hidden to enemy.
		Assert.Equal(FogVisibility.Visible, fog.GetTileVisibility(core.Players, 0, 5, 5));
		Assert.Equal(FogVisibility.Visible, fog.GetTileVisibility(core.Players, 1, 5, 5));
		Assert.Equal(FogVisibility.Unexplored, fog.GetTileVisibility(core.Players, 2, 5, 5));
		Assert.False(fog.IsUnitVisibleTo(world, 0, enemyEntity));
		Assert.True(fog.IsUnitVisibleTo(world, 2, enemyEntity));

		// Move far away and step -> old tile becomes Explored, new tile is Visible, distant tile stays Unexplored.
		unit.Set(new TransformComponent
		{
			Position = new Vector2d((Fixed64)640, (Fixed64)160),
			PreviousPosition = new Vector2d((Fixed64)640, (Fixed64)160),
		});
		core.Step((Fixed64)0.1);

		Assert.Equal(FogVisibility.Explored, fog.GetTileVisibility(core.Players, 0, 5, 5));
		Assert.Equal(FogVisibility.Visible, fog.GetTileVisibility(core.Players, 0, 20, 5));
		Assert.Equal(FogVisibility.Unexplored, fog.GetTileVisibility(core.Players, 0, 25, 25));
	}

	[Fact]
	public void SetFogOfWarCommandRequiresSandboxMode()
	{
		using var session = LoadBaseSession();

		// Non-sandbox match ignores toggle command.
		using (var normalCore = new GameCore(session.Content)
		{
			Rules = new MatchRules(FogOfWarEnabled: true, SandboxMode: false),
		})
		{
			var world = normalCore.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), session.Content));
			var fog = FogOfWarService.GetOrCreate(world);
			Assert.True(fog.Enabled);

			normalCore.Enqueue(new SetFogOfWarCommand(false) { WorldKey = world.Key, PlayerId = 0 });
			normalCore.Step((Fixed64)0.1);
			Assert.True(fog.Enabled);
		}

		// Sandbox match allows live toggle off and back on.
		using (var sandboxCore = new GameCore(session.Content)
		{
			Rules = new MatchRules(FogOfWarEnabled: false, SandboxMode: true),
		})
		{
			var world = sandboxCore.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), session.Content));
			var fog = FogOfWarService.GetOrCreate(world);
			Assert.False(fog.Enabled);
			Assert.Equal(FogVisibility.Visible, fog.GetTileVisibility(sandboxCore.Players, 0, 15, 15));

			sandboxCore.Enqueue(new SetFogOfWarCommand(true) { WorldKey = world.Key, PlayerId = 0 });
			sandboxCore.Step((Fixed64)0.1);
			Assert.True(fog.Enabled);
			Assert.Equal(FogVisibility.Unexplored, fog.GetTileVisibility(sandboxCore.Players, 0, 15, 15));
		}
	}

	[Fact]
	public void TurretAndAttackOrderRespectFogOfWar()
	{
		using var session = LoadBaseSession();
		using var core = new GameCore(session.Content)
		{
			Rules = new MatchRules(FogOfWarEnabled: true, SandboxMode: false),
		};
		core.SetPlayerTeam(0, 0);
		core.SetPlayerTeam(1, 1);

		var walkableMap = new Map(32, 32);
		walkableMap.Tilesets.Add(new TileSetData { TileSet = "base:tileset/testTile", FirstGid = 1 });
		for (var y = 0; y < 32; y++)
		for (var x = 0; x < 32; x++)
			walkableMap.Tiles[x, y] = 1;

		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(walkableMap, session.Content));
		var shooterDef = new EntityDef("longRangeShooter")
		{
			MaxHealth = 100,
			Texture = "Textures/Units/Test/test#circle",
			Traits =
			[
				new VisionTrait { Range = (Fixed64)96 },
				new MovementTrait { MaxVelocity = (Fixed64)60, RotationalVelocity = (Fixed64)10 },
				new TurretsTrait
				{
					Turrets =
					[
						new()
						{
							Range = (Fixed64)300,
							Delay = (Fixed64)0.5,
							TurnSpeed = (Fixed64)10,
							Projectile = new()
							{
								DirectDamage = 10,
								Delivery = new Content.Base.Definitions.Turrets.InstantDeliveryDef
								{
									BeamWidth = (Fixed64)2,
									BeamDuration = (Fixed64)0.1,
								},
							},
						},
					],
				},
			],
		};
		var targetDef = CreateTestTarget();

		// Place enemy within weapon range (300) but OUTSIDE vision range (96).
		var (shooter, shooterId) = SpawnUnit(world, shooterDef, 160f, 160f, ownerPlayerId: 0);
		var (enemy, enemyId) = SpawnUnit(world, targetDef, 360f, 160f, ownerPlayerId: 1);

		core.Step((Fixed64)0.1);
		Assert.Equal(targetDef.MaxHealth, enemy.Get<HealthComponent>().Health);

		// Attack command against fog-hidden enemy must be ignored (no combat order created).
		core.Enqueue(new WaypointCommand(
			new UnitGroup([shooterId]),
			WaypointType.Attack,
			WaypointAddType.Replace,
			new UnitTarget(enemyId))
		{
			WorldKey = world.Key,
			PlayerId = 0,
		});
		core.Step((Fixed64)0.1);
		Assert.False(shooter.Has<CombatOrderComponent>());

		// Bring enemy inside vision range (distance 64 <= 96): attack order locks and turret fires.
		enemy.Set(new TransformComponent
		{
			Position = new Vector2d((Fixed64)224, (Fixed64)160),
			PreviousPosition = new Vector2d((Fixed64)224, (Fixed64)160),
		});
		core.Step((Fixed64)0.1);

		core.Enqueue(new WaypointCommand(
			new UnitGroup([shooterId]),
			WaypointType.Attack,
			WaypointAddType.Replace,
			new UnitTarget(enemyId))
		{
			WorldKey = world.Key,
			PlayerId = 0,
		});
		core.Step((Fixed64)0.1);
		Assert.True(shooter.Has<CombatOrderComponent>());
		Assert.Equal(CombatOrderKind.AttackUnit, shooter.Get<CombatOrderComponent>().Kind);
		Assert.Equal(enemyId, shooter.Get<CombatOrderComponent>().TargetUnit);

		// Issuing Move cancels the CombatOrder.
		core.Enqueue(new WaypointCommand(
			new UnitGroup([shooterId]),
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(new Vector2d((Fixed64)100, (Fixed64)100)))
		{
			WorldKey = world.Key,
			PlayerId = 0,
		});
		core.Step((Fixed64)0.1);
		Assert.Equal(CombatOrderKind.None, shooter.Get<CombatOrderComponent>().Kind);
	}

	[Fact]
	public void AttackOrderPursuesOutOfRangeEnemyAndCancelsWhenTargetLeavesVision()
	{
		using var session = LoadBaseSession();
		using var core = new GameCore(session.Content)
		{
			Rules = new MatchRules(FogOfWarEnabled: true, SandboxMode: false),
		};
		core.SetPlayerTeam(0, 0);
		core.SetPlayerTeam(1, 1);

		var walkableMap = new Map(32, 32);
		walkableMap.Tilesets.Add(new TileSetData { TileSet = "base:tileset/testTile", FirstGid = 1 });
		for (var y = 0; y < 32; y++)
		for (var x = 0; x < 32; x++)
			walkableMap.Tiles[x, y] = 1;

		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(walkableMap, session.Content));
		var infantryDef = CreateTestInfantry(); // vision 256, weapon range 160
		var targetDef = CreateTestTarget();

		// Enemy is visible (distance 220 <= 256) but outside weapon range (220 > 160).
		var (attacker, attackerId) = SpawnUnit(world, infantryDef, 160f, 160f, ownerPlayerId: 0);
		var (enemy, enemyId) = SpawnUnit(world, targetDef, 380f, 160f, ownerPlayerId: 1);

		core.Step((Fixed64)0.1);
		core.Enqueue(new WaypointCommand(
			new UnitGroup([attackerId]),
			WaypointType.Attack,
			WaypointAddType.Replace,
			new UnitTarget(enemyId))
		{
			WorldKey = world.Key,
			PlayerId = 0,
		});
		core.Step((Fixed64)0.1);
		Assert.Equal(CombatOrderKind.AttackUnit, attacker.Get<CombatOrderComponent>().Kind);
		Assert.True(world.Pathfinding.HasPath(new EntityHandle(attacker)));

		// Teleport enemy out of vision range -> AttackOrderSystem cancels the lock and clears path.
		enemy.Set(new TransformComponent
		{
			Position = new Vector2d((Fixed64)900, (Fixed64)900),
			PreviousPosition = new Vector2d((Fixed64)900, (Fixed64)900),
		});
		core.Step((Fixed64)0.1);
		Assert.Equal(CombatOrderKind.None, attacker.Get<CombatOrderComponent>().Kind);
		Assert.False(world.Pathfinding.HasPath(new EntityHandle(attacker)));
	}

	[Fact]
	public async Task SnapshotPreservesMatchRulesVisionFogGridAndCombatOrderWithMatchingHash()
	{
		using var session = LoadBaseSession();
		using var source = new GameCore(session.Content)
		{
			Rules = new MatchRules(FogOfWarEnabled: true, SandboxMode: true),
		};
		source.SetPlayerTeam(0, 0);
		source.SetPlayerTeam(1, 1);

		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(32, 32), session.Content));
		var infantryDef = CreateTestInfantry();
		var (unit, unitId) = SpawnUnit(sourceWorld, infantryDef, 160f, 160f, ownerPlayerId: 0);
		var (_, enemyId) = SpawnUnit(sourceWorld, infantryDef, 320f, 160f, ownerPlayerId: 1);

		// Move once to create Explored tiles, then lock onto enemy.
		unit.Set(new TransformComponent
		{
			Position = new Vector2d((Fixed64)192, (Fixed64)160),
			PreviousPosition = new Vector2d((Fixed64)192, (Fixed64)160),
		});
		source.Step((Fixed64)0.1);
		source.Enqueue(new WaypointCommand(
			new UnitGroup([unitId]),
			WaypointType.Attack,
			WaypointAddType.Replace,
			new UnitTarget(enemyId))
		{
			WorldKey = sourceWorld.Key,
			PlayerId = 0,
		});
		source.Step((Fixed64)0.1);

		source.Pause();
		var expectedHash = GameSnapshot.ComputeStateHash(source);
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, session.Content, TestContext.Current.CancellationToken);

		using var target = new GameCore(session.Content);
		target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), session.Content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Equal(source.Rules, target.Rules);
		Assert.Equal(expectedHash, GameSnapshot.ComputeStateHash(target));

		var restoredWorld = target.GetWorld(WorldKey.Primary);
		Assert.Equal(source.Rules, restoredWorld.Rules);
		var restoredFog = FogOfWarService.GetOrCreate(restoredWorld);
		Assert.True(restoredFog.Enabled);
		Assert.Equal(FogVisibility.Visible, restoredFog.GetTileVisibility(target.Players, 0, 6, 5));
		Assert.Equal(FogVisibility.Unexplored, restoredFog.GetTileVisibility(target.Players, 0, 30, 30));

		Assert.True(restoredWorld.Units.TryResolve(restoredWorld.World, unitId, out var restoredUnit));
		Assert.True(restoredUnit.Has<VisionComponent>());
		Assert.Equal((Fixed64)256, restoredUnit.Get<VisionComponent>().Range);
		Assert.True(restoredUnit.Has<CombatOrderComponent>());
		Assert.Equal(CombatOrderKind.AttackUnit, restoredUnit.Get<CombatOrderComponent>().Kind);
		Assert.Equal(enemyId, restoredUnit.Get<CombatOrderComponent>().TargetUnit);
	}

	[Fact]
	public void AttackOrderKeepsAdvancingUntilRearOffsetTurretEntersRange()
	{
		using var session = LoadBaseSession();
		using var core = new GameCore(session.Content)
		{
			Rules = new MatchRules(FogOfWarEnabled: false, SandboxMode: false),
		};
		core.SetPlayerTeam(0, 0);
		core.SetPlayerTeam(1, 1);

		var walkableMap = new Map(32, 32);
		walkableMap.Tilesets.Add(new TileSetData { TileSet = "base:tileset/testTile", FirstGid = 1 });
		for (var y = 0; y < 32; y++)
		for (var x = 0; x < 32; x++)
			walkableMap.Tiles[x, y] = 1;

		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(walkableMap, session.Content));
		var mobileBaseDef = CreateTestMobileBase();
		var enemyDef = new EntityDef("targetDummy")
		{
			MaxHealth = 200,
			Radius = 10,
			Texture = "Textures/Units/Test/test#circle",
		};

		// Hull center at (100, 160), turret offset [-16, 0] -> launcher at (84, 160).
		// Enemy at (388, 160) with radius 10 -> effective range threshold is 280 + 10 = 290.
		// Hull distance is 288 (<= 290, old bug stopped here!), while launcher distance is 304 (> 290).
		var (baseEntity, baseId) = SpawnUnit(world, mobileBaseDef, 100f, 160f, ownerPlayerId: 0);
		var (enemy, enemyId) = SpawnUnit(world, enemyDef, 388f, 160f, ownerPlayerId: 1);

		var launcher = Assert.Single(TurretHierarchy.GetOrCreate(world).GetChildren(world, baseEntity));
		Assert.Equal((Fixed64)84, launcher.Get<TransformComponent>().Position.X);

		core.Enqueue(new WaypointCommand(
			new UnitGroup([baseId]),
			WaypointType.Attack,
			WaypointAddType.Replace,
			new UnitTarget(enemyId))
		{
			WorldKey = world.Key,
			PlayerId = 0,
		});

		core.Step((Fixed64)0.1);
		Assert.True(world.Pathfinding.HasPath(new EntityHandle(baseEntity)));

		var stoppedInRange = false;
		for (var i = 0; i < 60; i++)
		{
			core.Step((Fixed64)0.1);
			if (!world.Pathfinding.HasPath(new EntityHandle(baseEntity)))
			{
				stoppedInRange = true;
				break;
			}
		}

		Assert.True(stoppedInRange);
		Assert.True(launcher.Get<TransformComponent>().Position.X >= (Fixed64)98);

		for (var i = 0; i < 30; i++)
			core.Step((Fixed64)0.1);

		Assert.True(enemy.Get<HealthComponent>().Health < 200);
	}
}
