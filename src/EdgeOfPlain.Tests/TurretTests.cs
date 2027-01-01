using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class TurretTests
{
	private readonly GameContent _content = TestBlueprints.CreateAndSeal();

	private ProjectileCatalog Projectiles => _content.GetOrAddExtension(static () => new ProjectileCatalog());

	[Fact]
	public void TurretsTraitWithFlightAndInstantProjectilesDeserializesFromJson()
	{
		_content.Schema.RegisterType(typeof(EntityDef));
		_content.Schema.RegisterType(typeof(TurretsTrait));
		_content.Schema.RegisterType(typeof(FlightDeliveryDef));
		_content.Schema.RegisterType(typeof(InstantDeliveryDef));
		_content.Schema.RegisterType(typeof(PierceProjectileTrait));
		_content.Schema.RegisterType(typeof(AreaDamageProjectileTrait));
		_content.Schema.RegisterConverter(new Fixed64Converter());
		_content.Schema.RegisterConverter(new Vector2DConverter());

		var json = """
		           {
		           	"type": "entity",
		           	"id": "tank",
		           	"maxHealth": 150,
		           	"texture": "Textures/Units/tank#hull",
		           	"traits": [
		           		{
		           			"type": "turretsTrait",
		           			"turrets": [
		           				{
		           					"offset": [8, 0],
		           					"initialRotation": 0.5,
		           					"texture": "Textures/Units/tank#mainTurret",
		           					"turnSpeed": 3.0,
		           					"range": 120.0,
		           					"warmupTime": 0.25,
		           					"delay": 1.5,
		           					"projectile": {
		           						"directDamage": 25,
		           						"texture": "Textures/Projectiles/shell",
		           						"delivery": {
		           							"type": "flight",
		           							"speed": 300.0,
		           							"turnSpeed": 2.0,
		           							"lifetime": 2.0,
		           							"hitRadius": 4.0
		           						},
		           						"traits": [
		           							{
		           								"type": "areaDamage",
		           								"damage": 15,
		           								"radius": 32.0,
		           								"edgeDamageRatio": 0.5,
		           								"friendlyFire": false,
		           								"excludeDirectTarget": true
		           							}
		           						]
		           					}
		           				},
		           				{
		           					"offset": [-4, 6],
		           					"texture": "Textures/Units/tank#laser",
		           					"turnSpeed": 6.0,
		           					"range": 200.0,
		           					"delay": 1.0,
		           					"projectile": {
		           						"directDamage": 40,
		           						"texture": "Textures/Projectiles/beam",
		           						"delivery": {
		           							"type": "instant",
		           							"beamWidth": 3.5,
		           							"beamDuration": 0.15
		           						},
		           						"traits": [
		           							{
		           								"type": "pierce",
		           								"maxHits": 3,
		           								"damageFalloff": 0.8
		           							}
		           						]
		           					}
		           				}
		           			]
		           		}
		           	]
		           }
		           """;

		var entity = Assert.IsType<EntityDef>(ContentSerializer.Deserialize<ContentDef>(json, _content.Schema));
		var trait = Assert.Single(entity.Traits.OfType<TurretsTrait>());
		Assert.Equal(2, trait.Turrets.Count);

		var main = trait.Turrets[0];
		Assert.Equal(new Vector2d((Fixed64)8, Fixed64.Zero), main.Offset);
		Assert.Equal((Fixed64)0.5, main.InitialRotation);
		Assert.Equal("Textures/Units/tank#mainTurret", main.Texture);
		Assert.Equal((Fixed64)3, main.TurnSpeed);
		Assert.Equal((Fixed64)120, main.Range);
		Assert.Equal((Fixed64)0.25, main.WarmupTime);
		Assert.Equal((Fixed64)1.5, main.Delay);
		Assert.NotNull(main.Projectile);
		Assert.Equal(25, main.Projectile.DirectDamage);
		Assert.Equal("Textures/Projectiles/shell", main.Projectile.Texture);

		var flight = Assert.IsType<FlightDeliveryDef>(main.Projectile.Delivery);
		Assert.Equal((Fixed64)300, flight.Speed);
		Assert.Equal((Fixed64)2, flight.TurnSpeed);
		Assert.Equal((Fixed64)2, flight.Lifetime);
		Assert.Equal((Fixed64)4, flight.HitRadius);

		var areaDamage = Assert.IsType<AreaDamageProjectileTrait>(Assert.Single(main.Projectile.Traits));
		Assert.Equal(15, areaDamage.Damage);
		Assert.Equal((Fixed64)32, areaDamage.Radius);
		Assert.Equal((Fixed64)0.5, areaDamage.EdgeDamageRatio);
		Assert.False(areaDamage.FriendlyFire);
		Assert.True(areaDamage.ExcludeDirectTarget);

		var laser = trait.Turrets[1];
		Assert.NotNull(laser.Projectile);
		Assert.Equal(40, laser.Projectile.DirectDamage);
		var instant = Assert.IsType<InstantDeliveryDef>(laser.Projectile.Delivery);
		Assert.Equal((Fixed64)3.5, instant.BeamWidth);
		Assert.Equal((Fixed64)0.15, instant.BeamDuration);

		var pierce = Assert.IsType<PierceProjectileTrait>(Assert.Single(laser.Projectile.Traits));
		Assert.Equal(3, pierce.MaxHits);
		Assert.Equal((Fixed64)0.8, pierce.DamageFalloff);
	}

	[Fact]
	public void SpawnCreatesSplitTurretComponentsAndCompilesProjectileIds()
	{
		using var world = new GameWorld(GameMap.Build(new Map(4, 4), _content), _content);
		var def = CreateTurretedUnit("tank",
			new TurretDef
			{
				Offset = new Vector2d((Fixed64)10, Fixed64.Zero),
				TurnSpeed = (Fixed64)2,
				Range = (Fixed64)150,
				WarmupTime = (Fixed64)0.2,
				Delay = (Fixed64)1.2,
				Projectile = new ProjectileDef
				{
					DirectDamage = 30,
					Delivery = new FlightDeliveryDef { Speed = (Fixed64)200 },
				},
			},
			new TurretDef
			{
				Offset = new Vector2d(Fixed64.Zero, (Fixed64)6),
				InitialRotation = Fixed64.Pi / (Fixed64)2,
				TurnSpeed = (Fixed64)4,
				Range = (Fixed64)90,
				Delay = (Fixed64)0.5,
			});

		var rotation = Fixed64.Pi / (Fixed64)2;
		var position = new Vector2d((Fixed64)100, (Fixed64)200);
		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent
		{
			Position = position,
			PreviousPosition = position,
			Rotation = rotation,
			PreviousRotation = rotation,
		}) { PlayerId = 3 });

		Assert.Equal(3, world.World.Size);

		var units = world.Units;
		Assert.Equal(1, units.Count);

		var parent = SingleHost(world.World);
		Assert.True(units.TryGet(parent, out var parentId));
		Assert.Equal(2, parent.Get<TurretHostComponent>().Count);

		var hierarchy = TurretHierarchy.GetOrCreate(world);
		Assert.Equal(1, hierarchy.ParentCount);
		Assert.Equal(2, hierarchy.TurretCount);

		var children = hierarchy.GetChildren(world, parent);
		Assert.Equal(2, children.Count);

		for (var i = 0; i < children.Count; i++)
		{
			var child = children[i];
			Assert.False(units.TryGet(child, out _));
			Assert.False(child.Has<HealthComponent>());
			Assert.False(child.Has<CollisionComponent>());

			var mount = child.Get<TurretMountComponent>();
			Assert.Equal(parentId, mount.Parent);
			Assert.Equal(i, mount.SlotIndex);
			Assert.True(hierarchy.TryGetParent(world, child, out var resolvedParent));
			Assert.Equal(parent, resolvedParent);
		}

		// Slot 0: armed turret with compiled projectile id and warmup/delay timers
		var aim0 = children[0].Get<TurretAimComponent>();
		Assert.False(aim0.Target.IsValid);
		Assert.Equal((Fixed64)150, aim0.Range);
		Assert.Equal((Fixed64)2, aim0.TurnSpeed);

		var weapon0 = children[0].Get<TurretWeaponComponent>();
		Assert.NotEqual(ProjectileCatalog.NoneId, weapon0.ProjectileId);
		Assert.Equal((Fixed64)0.2, weapon0.WarmupTime);
		Assert.Equal((Fixed64)0.2, weapon0.WarmupRemaining);
		Assert.Equal((Fixed64)1.2, weapon0.DelayTime);
		Assert.Equal(Fixed64.Zero, weapon0.DelayRemaining);
		Assert.Equal(30, Projectiles.Get(weapon0.ProjectileId).Definition.DirectDamage);

		// Slot 1: unarmed turret has ProjectileId == NoneId
		var aim1 = children[1].Get<TurretAimComponent>();
		Assert.Equal((Fixed64)90, aim1.Range);
		Assert.Equal((Fixed64)4, aim1.TurnSpeed);
		Assert.Equal(ProjectileCatalog.NoneId, children[1].Get<TurretWeaponComponent>().ProjectileId);

		// Rotating (10, 0) by +pi/2 => (0, 10)
		var firstTransform = children[0].Get<TransformComponent>();
		Assert.True(Vector2d.Approximately(firstTransform.Position, new Vector2d((Fixed64)100, (Fixed64)210), (Fixed64)0.01));
		Assert.Equal(AngleExtension.Normalize(rotation), firstTransform.Rotation);
		Assert.Equal(firstTransform.Position, firstTransform.PreviousPosition);

		// Rotating (0, 6) by +pi/2 => (-6, 0), rotation = pi/2 + pi/2 = pi (normalized)
		var secondTransform = children[1].Get<TransformComponent>();
		Assert.True(Vector2d.Approximately(secondTransform.Position, new Vector2d((Fixed64)94, (Fixed64)200), (Fixed64)0.01));
		Assert.Equal(AngleExtension.Normalize(rotation + Fixed64.Pi / (Fixed64)2), secondTransform.Rotation);
	}

	[Fact]
	public void ProjectileBlueprintBuildsFlightAndBeamEntitiesWithIndependentTraits()
	{
		using var world = World.Create();

		var rocketId = Projectiles.Register("test:rocket", new ProjectileDef
		{
			DirectDamage = 50,
			TargetLayers = SpatialLayer.Ground | SpatialLayer.Air,
			Delivery = new FlightDeliveryDef
			{
				Speed = (Fixed64)240,
				TurnSpeed = Fixed64.Zero,
				Lifetime = (Fixed64)3,
				HitRadius = (Fixed64)6,
			},
			Traits =
			[
				new AreaDamageProjectileTrait
				{
					Damage = 35,
					Radius = (Fixed64)48,
					EdgeDamageRatio = (Fixed64)0.4,
					FriendlyFire = true,
					ExcludeDirectTarget = true,
				},
			],
		});

		var rocketBp = Projectiles.Get(rocketId);
		Assert.False(rocketBp.IsInstant);

		var groundTarget = ProjectileTarget.Ground(new Vector2d((Fixed64)300, (Fixed64)400));
		var rocket = rocketBp.CreateFlightEntity(
			world,
			new Vector2d((Fixed64)10, (Fixed64)20),
			Fixed64.Zero,
			ownerPlayerId: 2,
			sourceUnitId: new UnitId(9),
			groundTarget);

		Assert.True(rocket.Has<TransformComponent>());
		Assert.Equal(2, rocket.Get<OwnerComponent>().PlayerId);
		Assert.False(rocket.Has<PierceComponent>());
		Assert.True(rocket.Has<AreaDamageComponent>());

		var proj = rocket.Get<ProjectileComponent>();
		Assert.Equal(rocketId, proj.ProjectileId);
		Assert.Equal(new UnitId(9), proj.Source);
		Assert.Equal(ProjectileTargetKind.Ground, proj.Target.Kind);
		Assert.Equal(new Vector2d((Fixed64)300, (Fixed64)400), proj.Target.Position);
		Assert.Equal(50, proj.DirectDamage);
		Assert.Equal((Fixed64)240, proj.Speed);
		Assert.Equal(Fixed64.Zero, proj.TurnSpeed);
		Assert.Equal((Fixed64)3, proj.RemainingLifetime);
		Assert.Equal((Fixed64)6, proj.HitRadius);
		Assert.Equal(SpatialLayer.Ground | SpatialLayer.Air, proj.TargetLayers);

		var area = rocket.Get<AreaDamageComponent>();
		Assert.Equal(35, area.Damage);
		Assert.Equal((Fixed64)48, area.Radius);
		Assert.Equal((Fixed64)0.4, area.EdgeDamageRatio);
		Assert.True(area.FriendlyFire);
		Assert.True(area.ExcludeDirectTarget);

		// Instant beam with unlimited pierce
		var laserId = Projectiles.Register("test:laser", new ProjectileDef
		{
			DirectDamage = 80,
			Delivery = new InstantDeliveryDef
			{
				BeamWidth = (Fixed64)2,
				BeamDuration = (Fixed64)0.2,
			},
			Traits =
			[
				new PierceProjectileTrait { MaxHits = 0, DamageFalloff = (Fixed64)0.75 },
			],
		});

		var laserBp = Projectiles.Get(laserId);
		Assert.True(laserBp.IsInstant);
		Assert.Throws<InvalidOperationException>(() =>
			laserBp.CreateFlightEntity(world, Vector2d.Zero, Fixed64.Zero, 0, UnitId.Invalid, ProjectileTarget.None));

		var beam = laserBp.CreateBeamEffect(world, Vector2d.Zero, new Vector2d((Fixed64)100, Fixed64.Zero));
		Assert.NotNull(beam);
		Assert.Equal(laserId, beam.Value.Get<BeamEffectComponent>().ProjectileId);
		Assert.Equal((Fixed64)0.2, beam.Value.Get<BeamEffectComponent>().RemainingDuration);

		var noVisualLaserId = Projectiles.Register("test:instant-silent", new ProjectileDef
		{
			DirectDamage = 10,
			Delivery = new InstantDeliveryDef { BeamDuration = Fixed64.Zero },
		});
		Assert.Null(Projectiles.Get(noVisualLaserId).CreateBeamEffect(world, Vector2d.Zero, Vector2d.One));
	}

	[Fact]
	public void PierceComponentTracksHitHistoryAndUnlimitedHits()
	{
		var finite = new PierceComponent
		{
			RemainingHits = 2,
			DamageFalloff = (Fixed64)0.5,
		};

		var u1 = new UnitId(10);
		var u2 = new UnitId(20);
		Assert.False(finite.IsUnlimited);
		Assert.False(finite.HasHit(u1));

		finite.RecordHit(u1);
		Assert.True(finite.HasHit(u1));
		Assert.Equal(1, finite.RemainingHits);
		Assert.Equal(1, finite.HitCount);

		finite.RecordHit(u2);
		Assert.True(finite.HasHit(u2));
		Assert.Equal(0, finite.RemainingHits);

		var unlimited = new PierceComponent
		{
			RemainingHits = PierceComponent.UnlimitedHits,
			DamageFalloff = Fixed64.One,
		};
		Assert.True(unlimited.IsUnlimited);

		for (var i = 1; i <= 10; i++) unlimited.RecordHit(new UnitId(i));
		Assert.Equal(PierceComponent.UnlimitedHits, unlimited.RemainingHits);
		Assert.Equal(10, unlimited.HitCount);
		// Ring buffer keeps the most recent 8 hits (3..10)
		Assert.False(unlimited.HasHit(new UnitId(1)));
		Assert.False(unlimited.HasHit(new UnitId(2)));
		Assert.True(unlimited.HasHit(new UnitId(3)));
		Assert.True(unlimited.HasHit(new UnitId(10)));
	}

	[Fact]
	public void EmptyTurretsTraitCreatesZeroChildEntities()
	{
		using var world = new GameWorld(GameMap.Build(new Map(4, 4), _content), _content);
		var def = CreateTurretedUnit("empty");

		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent()));

		Assert.Equal(1, world.World.Size);
		var parent = SingleHost(world.World);
		Assert.Equal(0, parent.Get<TurretHostComponent>().Count);
		Assert.Null(TurretHierarchy.TryGet(world));
	}

	[Fact]
	public void TransformSystemFollowsParentMotionAndSkipsStationaryHosts()
	{
		using var world = new GameWorld(GameMap.Build(new Map(4, 4), _content), _content);
		var def = CreateTurretedUnit("tank",
			new TurretDef { Offset = new Vector2d((Fixed64)10, Fixed64.Zero) });

		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent
		{
			Position = Vector2d.Zero,
			PreviousPosition = Vector2d.Zero,
			Rotation = Fixed64.Zero,
			PreviousRotation = Fixed64.Zero,
		}));

		var parent = SingleHost(world.World);
		var turret = Assert.Single(TurretHierarchy.GetOrCreate(world).GetChildren(world, parent));

		var prevSystem = new PreviousTransformFrameSystem();
		var turretSystem = new TurretTransformSystem();

		// Perturb turret manually while parent is stationary: fast-path must skip touching it.
		var sentinel = new Vector2d((Fixed64)999, (Fixed64)999);
		var perturbed = turret.Get<TransformComponent>();
		perturbed.Position = sentinel;
		turret.Set(perturbed);

		prevSystem.Operation(world, (Fixed64)0.016);
		turretSystem.Operation(world, (Fixed64)0.016);
		Assert.Equal(sentinel, turret.Get<TransformComponent>().Position);

		// Now move and rotate the parent: turret must sync and preserve PreviousPosition from prevSystem.
		prevSystem.Operation(world, (Fixed64)0.016);
		var moved = parent.Get<TransformComponent>();
		moved.Position = new Vector2d((Fixed64)50, (Fixed64)20);
		moved.Rotation = Fixed64.Pi / (Fixed64)2;
		parent.Set(moved);

		turretSystem.Operation(world, (Fixed64)0.016);

		var synced = turret.Get<TransformComponent>();
		Assert.Equal(sentinel, synced.PreviousPosition);
		Assert.True(Vector2d.Approximately(synced.Position, new Vector2d((Fixed64)50, (Fixed64)30), (Fixed64)0.01));
		Assert.Equal(AngleExtension.Normalize(Fixed64.Pi / (Fixed64)2), synced.Rotation);
	}

	[Fact]
	public void TransformSystemSyncsEvenWhenParentTeleportedBeforePreviousTransformFrame()
	{
		using var world = new GameWorld(GameMap.Build(new Map(4, 4), _content), _content);
		var def = CreateTurretedUnit("tank",
			new TurretDef { Offset = new Vector2d((Fixed64)5, Fixed64.Zero) });

		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent()));

		var parent = SingleHost(world.World);
		var turret = Assert.Single(TurretHierarchy.GetOrCreate(world).GetChildren(world, parent));

		// Teleport parent BEFORE PreviousTransformFrameSystem runs (e.g., from a command on previous tick).
		var teleported = parent.Get<TransformComponent>();
		teleported.Position = new Vector2d((Fixed64)100, (Fixed64)50);
		parent.Set(teleported);

		new PreviousTransformFrameSystem().Operation(world, Fixed64.Zero);
		new TurretTransformSystem().Operation(world, Fixed64.Zero);

		Assert.True(Vector2d.Approximately(
			turret.Get<TransformComponent>().Position,
			new Vector2d((Fixed64)105, (Fixed64)50),
			(Fixed64)0.01));
	}

	[Fact]
	public void DeleteParentCascadeDestroysAllChildTurrets()
	{
		var content = TestBlueprints.CreateAndSeal();
		content.Systems.RegisterLifecycleListener(new TurretLifecycleListener());
		using var world = new GameWorld(GameMap.Build(new Map(4, 4), content), content);
		var def = CreateTurretedUnit("battleship",
			new TurretDef { Offset = new Vector2d((Fixed64)10, Fixed64.Zero) },
			new TurretDef { Offset = new Vector2d((Fixed64)(-10), Fixed64.Zero) },
			new TurretDef { Offset = new Vector2d(Fixed64.Zero, (Fixed64)8) });

		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent()) { PlayerId = 1 });
		Assert.Equal(4, world.World.Size);

		var parent = SingleHost(world.World);
		Assert.True(world.Units.TryGet(parent, out var parentId));

		// Command from another player is rejected and must not delete turrets.
		new DeleteEntityApplier().Apply(world, new DeleteEntityCommand(parentId) { PlayerId = 2 });
		Assert.Equal(4, world.World.Size);

		// Valid deletion immediately cascade-destroys parent and all 3 turrets.
		new DeleteEntityApplier().Apply(world, new DeleteEntityCommand(parentId) { PlayerId = 1 });
		Assert.Equal(0, world.World.Size);

		var hierarchy = TurretHierarchy.GetOrCreate(world);
		Assert.Equal(0, hierarchy.ParentCount);
		Assert.Equal(0, hierarchy.TurretCount);
	}

	[Fact]
	public void RawParentDestroyCleansUpOrphanTurretsOnNextTransformStep()
	{
		using var world = new GameWorld(GameMap.Build(new Map(4, 4), _content), _content);
		var def = CreateTurretedUnit("tank",
			new TurretDef { Offset = new Vector2d((Fixed64)8, Fixed64.Zero) },
			new TurretDef { Offset = new Vector2d((Fixed64)(-8), Fixed64.Zero) });

		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent()));
		Assert.Equal(3, world.World.Size);

		var parent = SingleHost(world.World);
		world.Units.Unregister(parent);
		world.World.Destroy(parent);
		Assert.Equal(2, world.World.Size);

		new TurretTransformSystem().Operation(world, (Fixed64)0.016);

		Assert.Equal(0, world.World.Size);
		var hierarchy = TurretHierarchy.GetOrCreate(world);
		Assert.Equal(0, hierarchy.ParentCount);
		Assert.Equal(0, hierarchy.TurretCount);
	}

	[Fact]
	public async Task GameSnapshotPreservesSplitTurretsProjectilesBeamsAndRebuildsHierarchyCache()
	{
		var content = TestBlueprints.CreateAndSeal();
		var projectiles = content.GetOrAddExtension(static () => new ProjectileCatalog());
		content.Systems.RegisterLifecycleListener(new TurretLifecycleListener());
		using var source = new GameCore(content);
		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(4, 4), content));

		var def = CreateTurretedUnit("tank",
			new TurretDef { Offset = new Vector2d((Fixed64)12, Fixed64.Zero), TurnSpeed = (Fixed64)3 },
			new TurretDef { Offset = new Vector2d((Fixed64)(-6), (Fixed64)4), InitialRotation = Fixed64.Pi / (Fixed64)2 });

		var spawnPos = new Vector2d((Fixed64)40, (Fixed64)60);
		new SpawnEntityApplier().Apply(sourceWorld, new SpawnEntityCommand(def, new TransformComponent
		{
			Position = spawnPos,
			PreviousPosition = spawnPos,
			Rotation = Fixed64.Zero,
			PreviousRotation = Fixed64.Zero,
		}) { PlayerId = 1 });

		var sourceParent = SingleHost(sourceWorld.World);
		Assert.True(sourceWorld.Units.TryGet(sourceParent, out var parentId));

		var projId = projectiles.Register("snapshot:railgun", new ProjectileDef
		{
			DirectDamage = 60,
			Delivery = new FlightDeliveryDef
			{
				Speed = (Fixed64)250,
				TurnSpeed = (Fixed64)5,
				Lifetime = (Fixed64)2,
				HitRadius = (Fixed64)4,
			},
			Traits =
			[
				new PierceProjectileTrait { MaxHits = 4, DamageFalloff = (Fixed64)0.8 },
				new AreaDamageProjectileTrait { Damage = 20, Radius = (Fixed64)24, EdgeDamageRatio = (Fixed64)0.5 },
			],
		});
		var projEntity = projectiles.Get(projId).CreateFlightEntity(
			sourceWorld.World,
			new Vector2d((Fixed64)10, (Fixed64)10),
			Fixed64.Zero,
			ownerPlayerId: 1,
			sourceUnitId: parentId,
			ProjectileTarget.FromUnit(new UnitId(77), new Vector2d((Fixed64)50, (Fixed64)50)));

		var pierce = projEntity.Get<PierceComponent>();
		pierce.RecordHit(new UnitId(42));
		projEntity.Set(pierce);

		var beamId = projectiles.Register("snapshot:beam", new ProjectileDef
		{
			DirectDamage = 10,
			Delivery = new InstantDeliveryDef { BeamWidth = (Fixed64)2, BeamDuration = (Fixed64)0.25 },
		});
		projectiles.Get(beamId).CreateBeamEffect(
			sourceWorld.World,
			new Vector2d((Fixed64)1, (Fixed64)2),
			new Vector2d((Fixed64)30, (Fixed64)40));

		source.Pause();
		var hashBefore = GameSnapshot.ComputeStateHash(source);
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, content, TestContext.Current.CancellationToken);

		using var target = new GameCore(content);
		var restoredWorld = target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Equal(hashBefore, GameSnapshot.ComputeStateHash(target));
		Assert.Equal(5, restoredWorld.World.Size);

		// Verify restored projectile + pierce hit history + area damage + beam effect
		var restoredProjQuery = new QueryDescription().WithAll<ProjectileComponent, PierceComponent, AreaDamageComponent>();
		var restoredProjCount = 0;
		restoredWorld.World.Query(in restoredProjQuery,
			(ref ProjectileComponent p, ref PierceComponent pc, ref AreaDamageComponent ac) =>
			{
				restoredProjCount++;
				Assert.Equal(projId, p.ProjectileId);
				Assert.Equal(ProjectileTargetKind.Unit, p.Target.Kind);
				Assert.Equal(new UnitId(77), p.Target.Unit);
				Assert.Equal(60, p.DirectDamage);
				Assert.True(pc.HasHit(new UnitId(42)));
				Assert.Equal(3, pc.RemainingHits);
				Assert.Equal(20, ac.Damage);
				Assert.Equal((Fixed64)24, ac.Radius);
			});
		Assert.Equal(1, restoredProjCount);

		var restoredBeamQuery = new QueryDescription().WithAll<BeamEffectComponent>();
		var restoredBeamCount = 0;
		restoredWorld.World.Query(in restoredBeamQuery, (ref BeamEffectComponent b) =>
		{
			restoredBeamCount++;
			Assert.Equal(beamId, b.ProjectileId);
			Assert.Equal(new Vector2d((Fixed64)30, (Fixed64)40), b.End);
		});
		Assert.Equal(1, restoredBeamCount);

		// Freshly restored World must lazily rebuild TurretHierarchy from TurretMountComponent.Parent.
		Assert.True(restoredWorld.TryResolve(parentId, out var restoredParentHandle));
		var restoredParent = restoredParentHandle.Value;
		var hierarchy = TurretHierarchy.GetOrCreate(restoredWorld);
		var restoredTurrets = hierarchy.GetChildren(restoredWorld, restoredParent);
		Assert.Equal(2, restoredTurrets.Count);

		// Moving restored parent must move restored turrets.
		var moved = restoredParent.Get<TransformComponent>();
		moved.Position = new Vector2d((Fixed64)100, (Fixed64)100);
		restoredParent.Set(moved);
		new TurretTransformSystem().Operation(restoredWorld, (Fixed64)0.016);

		var bySlot = restoredTurrets.OrderBy(t => t.Get<TurretMountComponent>().SlotIndex).ToArray();
		Assert.True(Vector2d.Approximately(
			bySlot[0].Get<TransformComponent>().Position,
			new Vector2d((Fixed64)112, (Fixed64)100),
			(Fixed64)0.01));
		Assert.True(Vector2d.Approximately(
			bySlot[1].Get<TransformComponent>().Position,
			new Vector2d((Fixed64)94, (Fixed64)104),
			(Fixed64)0.01));

		// Deleting restored parent must immediately cascade-destroy its restored turrets (leaving projectile + beam).
		new DeleteEntityApplier().Apply(restoredWorld, new DeleteEntityCommand(parentId) { PlayerId = 1 });
		Assert.Equal(2, restoredWorld.World.Size);
		Assert.Equal(0, hierarchy.ParentCount);
		Assert.Equal(0, hierarchy.TurretCount);
	}

	[Fact]
	public async Task TurretVisualIdRegistersInCatalogAndRoundTripsInSnapshot()
	{
		var visuals = _content.GetOrAddExtension(static () => new TurretVisualCatalog());
		var def = CreateTurretedUnit("visualTank", new TurretDef
		{
			Offset = new Vector2d((Fixed64)2, Fixed64.Zero),
			MuzzleOffset = new Vector2d((Fixed64)25, Fixed64.Zero),
			Texture = "Textures/Units/Test/test#circle",
			TurnSpeed = (Fixed64)2.4,
			Range = (Fixed64)220,
			Delay = (Fixed64)1.6,
		});

		using var source = new GameCore(_content);
		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), _content));
		var parent = sourceWorld.SpawnEntity(def, new TransformComponent
		{
			Position = new Vector2d((Fixed64)128, (Fixed64)128),
		});

		var sourceTurret = Assert.Single(TurretHierarchy.GetOrCreate(sourceWorld).GetChildren(sourceWorld, parent));
		var sourceVisualId = sourceTurret.Get<TurretMountComponent>().VisualId;
		Assert.NotEqual(TurretVisualCatalog.NoneId, sourceVisualId);
		Assert.True(visuals.TryGet(sourceVisualId, out var blueprint));
		Assert.Equal("/assets/base/Textures/Units/Test/test#circle", blueprint.TexturePath?.FullName);

		source.Pause();
		var hashBefore = GameSnapshot.ComputeStateHash(source);
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, _content, TestContext.Current.CancellationToken);

		using var target = new GameCore(_content);
		var restoredWorld = target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), _content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Equal(hashBefore, GameSnapshot.ComputeStateHash(target));
		var restoredTurretQuery = new QueryDescription().WithAll<TurretMountComponent>();
		var restoredVisualId = TurretVisualCatalog.NoneId;
		restoredWorld.World.Query(in restoredTurretQuery, (ref TurretMountComponent mount) =>
		{
			restoredVisualId = mount.VisualId;
		});
		Assert.Equal(sourceVisualId, restoredVisualId);
	}

	private static EntityDef CreateTurretedUnit(string id, params TurretDef[] turrets)
		=> new(id)
		{
			MaxHealth = 100,
			Texture = "unit",
			Traits =
			[
				new TurretsTrait { Turrets = [.. turrets] },
			],
		};

	private static Entity SingleHost(World world)
	{
		var query = new QueryDescription().WithAll<TurretHostComponent>();
		var entities = new List<Entity>();
		world.Query(in query, entities.Add);
		return Assert.Single(entities);
	}
}
