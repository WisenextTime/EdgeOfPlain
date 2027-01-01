using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using EdgeOfPlain.Core.Mods;
using FixedMathSharp;
using Xunit;
using Zio;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class CombatProjectileTests
{
	private sealed class CustomEventTrait : ProjectileTraitDef
	{
		public ProjectileEventTrigger Trigger { get; set; } = ProjectileEventTrigger.OnHit;
		public string Tag { get; set; } = "";
	}

	private sealed class RecordingTraitCompiler(List<(ProjectileEventTrigger Trigger, string Tag, Vector2d Pos, UnitId DirectHit)> events)
		: ProjectileTraitCompiler<CustomEventTrait>
	{
		protected override ICompiledProjectileAction Compile(
			string parentKey,
			int traitIndex,
			CustomEventTrait trait,
			ProjectileCatalog catalog,
			int depth)
			=> new RecordingAction(trait.Trigger, trait.Tag, events);

		private sealed class RecordingAction(
			ProjectileEventTrigger triggers,
			string tag,
			List<(ProjectileEventTrigger, string, Vector2d, UnitId)> events) : ICompiledProjectileAction
		{
			public ProjectileEventTrigger Triggers { get; } = triggers;

			public void Execute(in ProjectileActionContext context)
				=> events.Add((context.Trigger, tag, context.Position, context.DirectHitUnitId));
		}
	}

	private readonly GameContent _content = TestBlueprints.CreateAndSeal();

	[Fact]
	public void ProjectileBlueprintResolvesTexturePathAndInheritsModResolverForNestedSplits()
	{
		var content = GameContent.CreateDefault();
		content.Components.Register<TurretHostComponent>();
		content.Components.Register<TurretMountComponent>();
		content.Components.Register<TurretAimComponent>();
		content.Components.Register<TurretWeaponComponent>();
		content.Components.Register<ProjectileComponent>();
		content.Components.Register<VerticalMissileComponent>();
		content.Components.Register<PierceComponent>();
		content.Components.Register<AreaDamageComponent>();
		content.Components.Register<BeamEffectComponent>();
		content.Components.Register<ArcEffectComponent>();

		var catalog = content.GetOrAddExtension(static () => new ProjectileCatalog());
		content.Blueprints.StageBinder(new TurretsTraitBinder(catalog), "test");
		content.Blueprints.Seal();

		var customDef = new EntityDef("customShooter")
		{
			MaxHealth = 100,
			Texture = "unit",
			Traits =
			[
				new TurretsTrait
				{
					Turrets =
					[
						new TurretDef
						{
							TurnSpeed = (Fixed64)5,
							Range = (Fixed64)100,
							Delay = (Fixed64)1,
							Projectile = new ProjectileDef
							{
								DirectDamage = 10,
								Texture = "Textures/Bullets/bullets#rifle",
								Delivery = new FlightDeliveryDef { Speed = (Fixed64)200, Lifetime = (Fixed64)1 },
								Traits =
								[
									new SplitProjectileTrait
									{
										Count = 2,
										Projectile = new ProjectileDef
										{
											DirectDamage = 5,
											Texture = "Textures/Bullets/bullets#shard",
											Delivery = new FlightDeliveryDef { Speed = (Fixed64)150, Lifetime = (Fixed64)1 },
										},
									},
									new SplitProjectileTrait
									{
										Count = 1,
										Projectile = new ProjectileDef
										{
											DirectDamage = 5,
											Texture = "",
											Delivery = new FlightDeliveryDef { Speed = (Fixed64)150, Lifetime = (Fixed64)1 },
										},
									},
								],
							},
						},
					],
				},
			],
		};
		customDef.SourceMod = new ModInfo("custom", new Version(1, 0, 0), "author", "desc");

		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(4, 4), content));
		var host = world.SpawnEntity(customDef, At(0, 0), ownerPlayerId: 1);
		var turret = Assert.Single(TurretHierarchy.GetOrCreate(world).GetChildren(world, host));
		var parentBp = catalog.Get(turret.Get<TurretWeaponComponent>().ProjectileId);

		Assert.Equal(new UPath("/assets/custom/Textures/Bullets/bullets#rifle"), parentBp.TexturePath);
		Assert.Equal(new UPath("/assets/custom/Textures/Bullets/bullets#shard"), catalog.Get(parentBp.Id + 1).TexturePath);
		Assert.Null(catalog.Get(parentBp.Id + 2).TexturePath);
	}

	[Fact]
	public void PlayerTableAlliesAndHostilityRulesWorkAndWorldExposesPlayers()
	{
		using var core = CreateCombatCore(out var world, out _);

		Assert.Same(core.Players, world.Players);

		core.SetPlayerTeam(1, 0);
		core.SetPlayerTeam(2, 0);
		core.SetPlayerTeam(3, 1);
		// Player 4 & 5 unassigned

		Assert.True(world.Players.AreAllies(1, 1));
		Assert.True(world.Players.AreAllies(1, 2));
		Assert.False(world.Players.AreAllies(1, 3));
		Assert.False(world.Players.AreAllies(4, 5));

		Assert.False(world.Players.AreHostile(1, 1));
		Assert.False(world.Players.AreHostile(1, 2));
		Assert.True(world.Players.AreHostile(1, 3));
		Assert.False(world.Players.AreHostile(1, PlayerTable.Neutral));
		Assert.False(world.Players.AreHostile(PlayerTable.Neutral, 3));
		Assert.True(world.Players.AreHostile(4, 5));
		Assert.True(world.Players.AreHostile(1, 4));
	}

	[Fact]
	public void ExtendedTurretAndProjectileDefinitionsDeserializeFromJson()
	{
		_content.Schema.RegisterType(typeof(EntityDef));
		_content.Schema.RegisterType(typeof(TurretsTrait));
		_content.Schema.RegisterType(typeof(FlightDeliveryDef));
		_content.Schema.RegisterType(typeof(InstantDeliveryDef));
		_content.Schema.RegisterType(typeof(ArcDeliveryDef));
		_content.Schema.RegisterType(typeof(PierceProjectileTrait));
		_content.Schema.RegisterType(typeof(AreaDamageProjectileTrait));
		_content.Schema.RegisterType(typeof(SplitProjectileTrait));
		_content.Schema.RegisterConverter(new Fixed64Converter());
		_content.Schema.RegisterConverter(new Vector2DConverter());

		var json = """
		           {
		           	"type": "entity",
		           	"id": "warrior",
		           	"maxHealth": 200,
		           	"texture": "Textures/Units/warrior",
		           	"traits": [
		           		{
		           			"type": "turretsTrait",
		           			"turrets": [
		           				{
		           					"muzzleOffset": [12, -4],
		           					"lockToHost": true,
		           					"canFireWhileMoving": true,
		           					"range": 60.0,
		           					"delay": 1.0,
		           					"projectile": {
		           						"directDamage": 35,
		           						"friendlyFire": true,
		           						"delivery": {
		           							"type": "arc",
		           							"radius": 55.0,
		           							"arcAngle": 1.57,
		           							"maxTargets": 3,
		           							"effectDuration": 0.2
		           						},
		           						"traits": [
		           							{
		           								"type": "split",
		           								"trigger": "OnDetonate",
		           								"count": 3,
		           								"spreadAngle": 1.0,
		           								"inheritTarget": false,
		           								"projectile": {
		           									"directDamage": 15,
		           									"delivery": {
		           										"type": "flight",
		           										"speed": 250.0,
		           										"turnSpeed": 4.0,
		           										"lifetime": 1.5,
		           										"hitRadius": 4.0,
		           										"explodeOnExpire": true,
		           										"collideAlongPath": false
		           									},
		           									"traits": [
		           										{
		           											"type": "pierce",
		           											"maxHits": 4,
		           											"damageFalloff": 0.75,
		           											"falloffMode": "Exponential",
		           											"rehitCooldown": 0.5,
		           											"postHitStraightTime": 0.4
		           										}
		           									]
		           								}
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
		var turretDef = trait.Turrets[0];
		var proj = turretDef.Projectile!;

		Assert.Equal(new Vector2d((Fixed64)12, (Fixed64)(-4)), turretDef.MuzzleOffset);
		Assert.True(turretDef.LockToHost);
		Assert.True(turretDef.CanFireWhileMoving);
		Assert.Equal(Fixed64.Zero, turretDef.TurnSpeed);
		Assert.True(proj.FriendlyFire);
		var arc = Assert.IsType<ArcDeliveryDef>(proj.Delivery);
		Assert.Equal((Fixed64)55, arc.Radius);
		Assert.Equal((Fixed64)1.57, arc.ArcAngle);
		Assert.Equal(3, arc.MaxTargets);
		Assert.Equal((Fixed64)0.2, arc.EffectDuration);

		var split = Assert.IsType<SplitProjectileTrait>(Assert.Single(proj.Traits));
		Assert.Equal(ProjectileEventTrigger.OnDetonate, split.Trigger);
		Assert.Equal(3, split.Count);
		Assert.Equal((Fixed64)1, split.SpreadAngle);
		Assert.False(split.InheritTarget);
		Assert.NotNull(split.Projectile);

		var subFlight = Assert.IsType<FlightDeliveryDef>(split.Projectile.Delivery);
		Assert.True(subFlight.ExplodeOnExpire);
		Assert.False(subFlight.CollideAlongPath);

		var pierce = Assert.IsType<PierceProjectileTrait>(Assert.Single(split.Projectile.Traits));
		Assert.Equal(PierceFalloffMode.Exponential, pierce.FalloffMode);
		Assert.Equal((Fixed64)0.5, pierce.RehitCooldown);
		Assert.Equal((Fixed64)0.4, pierce.PostHitStraightTime);
	}

	[Fact]
	public void TurretFiresFlightInstantAndArcFromRotatedMuzzleOffset()
	{
		using var core = CreateCombatCore(out var world, out _);
		var muzzleOffset = new Vector2d((Fixed64)12, (Fixed64)(-4));
		var unitPos = new Vector2d((Fixed64)100, (Fixed64)200);
		var rotation = Fixed64.Pi / (Fixed64)2; // +90°: (12, -4) -> (4, 12)
		var expectedMuzzle = unitPos + muzzleOffset.Rotate(FixedMath.Cos(rotation), FixedMath.Sin(rotation));

		var def = CreateTurretedUnit(
			"muzzleTest",
			new TurretDef
			{
				InitialRotation = rotation,
				MuzzleOffset = muzzleOffset,
				TurnSpeed = (Fixed64)10,
				Range = (Fixed64)200,
				Delay = (Fixed64)1,
				Projectile = new ProjectileDef
				{
					DirectDamage = 10,
					Delivery = new FlightDeliveryDef { Speed = (Fixed64)100, Lifetime = (Fixed64)2 },
				},
			},
			new TurretDef
			{
				InitialRotation = rotation,
				MuzzleOffset = muzzleOffset,
				TurnSpeed = (Fixed64)10,
				Range = (Fixed64)200,
				Delay = (Fixed64)1,
				Projectile = new ProjectileDef
				{
					DirectDamage = 10,
					Delivery = new InstantDeliveryDef { BeamWidth = (Fixed64)2, BeamDuration = (Fixed64)0.5 },
				},
			},
			new TurretDef
			{
				InitialRotation = rotation,
				MuzzleOffset = muzzleOffset,
				TurnSpeed = (Fixed64)10,
				Range = (Fixed64)200,
				Delay = (Fixed64)1,
				Projectile = new ProjectileDef
				{
					DirectDamage = 10,
					Delivery = new ArcDeliveryDef { Radius = (Fixed64)60, ArcAngle = Fixed64.Pi / (Fixed64)2, EffectDuration = (Fixed64)0.5 },
				},
			});

		var shooter = world.SpawnEntity(def, new TransformComponent { Position = unitPos, PreviousPosition = unitPos }, ownerPlayerId: 1);
		// Enemy directly ahead along +Y (+pi/2) within range of all three turrets.
		world.SpawnEntity(TestBlueprints.Unit("target", maxHealth: 200, radius: 10), At(100, 280), ownerPlayerId: 2);

		var turrets = TurretHierarchy.GetOrCreate(world).GetChildren(world, shooter);
		Assert.All(turrets, t => Assert.Equal(muzzleOffset, t.Get<TurretWeaponComponent>().MuzzleOffset));

		core.Step((Fixed64)0.1);

		var projQuery = new QueryDescription().WithAll<TransformComponent, ProjectileComponent>();
		var projCount = 0;
		world.World.Query(in projQuery, (ref TransformComponent tr) =>
		{
			projCount++;
			Assert.True(Vector2d.Approximately(expectedMuzzle, tr.PreviousPosition, (Fixed64)0.01));
		});
		Assert.Equal(1, projCount);

		var beamQuery = new QueryDescription().WithAll<BeamEffectComponent>();
		var beamCount = 0;
		world.World.Query(in beamQuery, (ref BeamEffectComponent b) =>
		{
			beamCount++;
			Assert.True(Vector2d.Approximately(expectedMuzzle, b.Start, (Fixed64)0.01));
		});
		Assert.Equal(1, beamCount);

		var arcQuery = new QueryDescription().WithAll<ArcEffectComponent>();
		var arcCount = 0;
		world.World.Query(in arcQuery, (ref ArcEffectComponent a) =>
		{
			arcCount++;
			Assert.True(Vector2d.Approximately(expectedMuzzle, a.Origin, (Fixed64)0.01));
		});
		Assert.Equal(1, arcCount);
	}

	[Fact]
	public void LockToHostTurretRotatesHostBodyToAimAndFiresFromRotatedMuzzle()
	{
		using var core = CreateCombatCore(out var world, out _);
		var muzzleOffset = new Vector2d((Fixed64)10, (Fixed64)2);
		var def = new EntityDef("fixedGunner")
		{
			MaxHealth = 100,
			Texture = "unit",
			Traits =
			[
				new MovementTrait
				{
					MaxVelocity = (Fixed64)60,
					Acceleration = (Fixed64)100,
					RotationalVelocity = (Fixed64)10,
				},
				new TurretsTrait
				{
					Turrets =
					[
						new TurretDef
						{
							MuzzleOffset = muzzleOffset,
							LockToHost = true,
							Range = (Fixed64)200,
							Delay = (Fixed64)0.5,
							Projectile = new ProjectileDef
							{
								DirectDamage = 20,
								Delivery = new FlightDeliveryDef { Speed = (Fixed64)400, Lifetime = (Fixed64)1 },
							},
						},
					],
				},
			],
		};

		var hostPos = new Vector2d((Fixed64)100, (Fixed64)100);
		var host = world.SpawnEntity(def, new TransformComponent
		{
			Position = hostPos,
			PreviousPosition = hostPos,
			Rotation = Fixed64.Zero,
			PreviousRotation = Fixed64.Zero,
		}, ownerPlayerId: 1);
		var enemy = world.SpawnEntity(TestBlueprints.Unit("enemy", maxHealth: 100, radius: 10), At(100, 220), ownerPlayerId: 2);

		var turret = Assert.Single(TurretHierarchy.GetOrCreate(world).GetChildren(world, host));
		Assert.True(turret.Get<TurretAimComponent>().LockToHost);
		Assert.False(turret.Get<TurretWeaponComponent>().CanFireWhileMoving);

		// First step: host body rotates toward +pi/2, turret LocalRotation remains locked at 0.
		core.Step((Fixed64)0.1);
		Assert.True(host.Get<TransformComponent>().Rotation > Fixed64.Zero);
		Assert.Equal(Fixed64.Zero, turret.Get<TurretMountComponent>().LocalRotation);
		Assert.Equal(host.Get<TransformComponent>().Rotation, turret.Get<TransformComponent>().Rotation);
		Assert.Equal(100, enemy.Get<HealthComponent>().Health);

		// Next step finishes rotating to +pi/2 and fires from rotated muzzle.
		var expectedMuzzle = hostPos + muzzleOffset.Rotate(FixedMath.Cos(Fixed64.Pi / (Fixed64)2), FixedMath.Sin(Fixed64.Pi / (Fixed64)2));
		Vector2d? firedFrom = null;
		core.Step((Fixed64)0.1);
		var projQuery = new QueryDescription().WithAll<TransformComponent, ProjectileComponent>();
		world.World.Query(in projQuery, (ref TransformComponent tr) => firedFrom = tr.PreviousPosition);

		Assert.NotNull(firedFrom);
		Assert.True(Vector2d.Approximately(expectedMuzzle, firedFrom.Value, (Fixed64)0.5));
		Assert.Equal(Fixed64.Zero, turret.Get<TurretMountComponent>().LocalRotation);

		core.Step((Fixed64)0.3);
		Assert.Equal(80, enemy.Get<HealthComponent>().Health);
	}

	[Fact]
	public void CanFireWhileMovingDefaultsFalseAndControlsFiringDuringMovement()
	{
		using var core = CreateCombatCore(out var world, out _);
		var noMoveFireDef = new EntityDef("stopToShoot")
		{
			MaxHealth = 100,
			Texture = "unit",
			Traits =
			[
				new MovementTrait
				{
					MaxVelocity = (Fixed64)60,
					Acceleration = (Fixed64)100,
					RotationalVelocity = (Fixed64)10,
				},
				new TurretsTrait
				{
					Turrets =
					[
						new TurretDef
						{
							LockToHost = true,
							Range = (Fixed64)200,
							Delay = (Fixed64)0.5,
							Projectile = new ProjectileDef
							{
								DirectDamage = 20,
								Delivery = new FlightDeliveryDef { Speed = (Fixed64)400, Lifetime = (Fixed64)1 },
							},
						},
					],
				},
			],
		};
		var moveFireDef = new EntityDef("runAndGun")
		{
			MaxHealth = 100,
			Texture = "unit",
			Traits =
			[
				new MovementTrait
				{
					MaxVelocity = (Fixed64)60,
					Acceleration = (Fixed64)100,
					RotationalVelocity = (Fixed64)10,
				},
				new TurretsTrait
				{
					Turrets =
					[
						new TurretDef
						{
							TurnSpeed = (Fixed64)10,
							CanFireWhileMoving = true,
							Range = (Fixed64)200,
							Delay = (Fixed64)0.5,
							Projectile = new ProjectileDef
							{
								DirectDamage = 20,
								Delivery = new FlightDeliveryDef { Speed = (Fixed64)400, Lifetime = (Fixed64)1 },
							},
						},
					],
				},
			],
		};

		var enemy = world.SpawnEntity(TestBlueprints.Unit("enemy", maxHealth: 100, radius: 10), At(100, 0), ownerPlayerId: 2);
		var stopper = world.SpawnEntity(noMoveFireDef, At(0, 0), ownerPlayerId: 1);
		var runner = world.SpawnEntity(moveFireDef, At(0, 10), ownerPlayerId: 1);

		// Give both active paths and moving velocity.
		var stopperVel = stopper.Get<VelocityComponent>();
		stopperVel.Velocity = (Fixed64)30;
		stopper.Set(stopperVel);
		world.Pathfinding.SetPath(new EntityHandle(stopper), [new Vector2d((Fixed64)200, Fixed64.Zero)], 0);

		var runnerVel = runner.Get<VelocityComponent>();
		runnerVel.Velocity = (Fixed64)30;
		runner.Set(runnerVel);
		world.Pathfinding.SetPath(new EntityHandle(runner), [new Vector2d((Fixed64)200, (Fixed64)10)], 0);

		// Step while both are moving: runner fires, stopper does not fire and does not rotate body.
		core.Step((Fixed64)0.1);
		Assert.Equal(Fixed64.Zero, stopper.Get<TransformComponent>().Rotation);
		var projQuery = new QueryDescription().WithAll<ProjectileComponent>();
		Assert.Equal(1, world.World.CountEntities(in projQuery));

		// Also verify active path alone (velocity = 0) prevents LockToHost rotation and firing.
		stopperVel.Velocity = Fixed64.Zero;
		stopper.Set(stopperVel);
		core.Step((Fixed64)0.1);
		Assert.Equal(Fixed64.Zero, stopper.Get<TransformComponent>().Rotation);

		// Clear path on stopper: now stationary and fires.
		world.Pathfinding.ClearPath(new EntityHandle(stopper));
		var beforeHp = enemy.Get<HealthComponent>().Health;
		core.Step((Fixed64)0.1);
		core.Step((Fixed64)0.4);
		Assert.True(enemy.Get<HealthComponent>().Health < beforeHp);
	}

	[Fact]
	public void StationaryHostTurretSkipsAlliesAndNeutralRotatesWarpsUpAndFires()
	{
		using var core = CreateCombatCore(out var world, out _);
		core.SetPlayerTeam(1, 0);
		core.SetPlayerTeam(2, 0);
		core.SetPlayerTeam(3, 1);

		var shooterDef = CreateTurretedUnit("shooter", new TurretDef
		{
			TurnSpeed = (Fixed64)10,
			Range = (Fixed64)200,
			WarmupTime = (Fixed64)0.2,
			Delay = (Fixed64)0.5,
			Projectile = new ProjectileDef
			{
				DirectDamage = 25,
				Delivery = new FlightDeliveryDef
				{
					Speed = (Fixed64)500,
					Lifetime = (Fixed64)1,
					HitRadius = (Fixed64)4,
				},
			},
		});

		var shooter = world.SpawnEntity(shooterDef, At(0, 0), ownerPlayerId: 1);
		var ally = world.SpawnEntity(TestBlueprints.Unit("ally", maxHealth: 100), At(50, 0), ownerPlayerId: 2);
		var neutral = world.SpawnEntity(TestBlueprints.Unit("neutral", maxHealth: 100), At(0, 50), ownerPlayerId: PlayerTable.Neutral);
		var enemy = world.SpawnEntity(TestBlueprints.Unit("enemy", maxHealth: 100), At(0, 120), ownerPlayerId: 3);

		var turret = Assert.Single(TurretHierarchy.GetOrCreate(world).GetChildren(world, shooter));
		Assert.Equal(Fixed64.Zero, turret.Get<TransformComponent>().Rotation);

		// Step 1: acquires enemy (not closer ally or neutral), begins turning toward +pi/2.
		core.Step((Fixed64)0.1);
		var aim = turret.Get<TurretAimComponent>();
		Assert.True(world.Units.TryGet(enemy, out var enemyId));
		Assert.Equal(enemyId, aim.Target.Unit);
		Assert.True(turret.Get<TransformComponent>().Rotation > Fixed64.Zero);
		Assert.Equal(turret.Get<TransformComponent>().Rotation, turret.Get<TurretMountComponent>().LocalRotation);
		Assert.Equal(100, enemy.Get<HealthComponent>().Health);

		// Step 2-4: finishes turning (total 0.16s needed at 10 rad/s), finishes 0.2s warmup, fires and hits enemy.
		for (var i = 0; i < 4; i++) core.Step((Fixed64)0.1);

		Assert.Equal(75, enemy.Get<HealthComponent>().Health);
		Assert.Equal(100, ally.Get<HealthComponent>().Health);
		Assert.Equal(100, neutral.Get<HealthComponent>().Health);
	}

	[Fact]
	public void FlightProjectileRespectsCollideAlongPathAndDirectFriendlyFire()
	{
		using var core = CreateCombatCore(out var world, out var projectiles);
		core.SetPlayerTeam(1, 0);
		core.SetPlayerTeam(2, 0);
		core.SetPlayerTeam(3, 1);

		var shooter = world.SpawnEntity(TestBlueprints.Unit("s"), At(0, 0), ownerPlayerId: 1);
		Assert.True(world.Units.TryGet(shooter, out var shooterId));
		var ally = world.SpawnEntity(TestBlueprints.Unit("ally", maxHealth: 100, radius: 12), At(50, 0), ownerPlayerId: 2);
		var frontEnemy = world.SpawnEntity(TestBlueprints.Unit("front", maxHealth: 100, radius: 12), At(100, 0), ownerPlayerId: 3);
		var backEnemy = world.SpawnEntity(TestBlueprints.Unit("back", maxHealth: 100, radius: 12), At(160, 0), ownerPlayerId: 3);
		Assert.True(world.Units.TryGet(backEnemy, out var backId));

		// Case 1: CollideAlongPath=true, FriendlyFire=false -> passes ally, blocked by frontEnemy.
		var normalId = projectiles.Register("test:normal", new ProjectileDef
		{
			DirectDamage = 20,
			FriendlyFire = false,
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)300, Lifetime = (Fixed64)2, CollideAlongPath = true },
		});
		projectiles.Get(normalId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, shooterId,
			ProjectileTarget.FromUnit(backId, new Vector2d((Fixed64)160, Fixed64.Zero)),
			world.AllocateSimulationId());

		core.Step((Fixed64)1);
		Assert.Equal(100, ally.Get<HealthComponent>().Health);
		Assert.Equal(80, frontEnemy.Get<HealthComponent>().Health);
		Assert.Equal(100, backEnemy.Get<HealthComponent>().Health);

		// Case 2: CollideAlongPath=false -> ignores frontEnemy and hits explicit target backEnemy.
		var mortarId = projectiles.Register("test:lob", new ProjectileDef
		{
			DirectDamage = 30,
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)300, Lifetime = (Fixed64)2, CollideAlongPath = false },
		});
		projectiles.Get(mortarId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, shooterId,
			ProjectileTarget.FromUnit(backId, new Vector2d((Fixed64)160, Fixed64.Zero)),
			world.AllocateSimulationId());

		core.Step((Fixed64)1);
		Assert.Equal(80, frontEnemy.Get<HealthComponent>().Health);
		Assert.Equal(70, backEnemy.Get<HealthComponent>().Health);

		// Case 3: FriendlyFire=true -> hits ally blocking the path.
		var ffId = projectiles.Register("test:ff", new ProjectileDef
		{
			DirectDamage = 15,
			FriendlyFire = true,
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)300, Lifetime = (Fixed64)2, CollideAlongPath = true },
		});
		projectiles.Get(ffId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, shooterId,
			ProjectileTarget.FromUnit(backId, new Vector2d((Fixed64)160, Fixed64.Zero)),
			world.AllocateSimulationId());

		core.Step((Fixed64)1);
		Assert.Equal(85, ally.Get<HealthComponent>().Health);
	}

	[Fact]
	public void GroundArrivalDetonatesAndExplodeOnExpireSwitchControlsTimeoutBlast()
	{
		using var core = CreateCombatCore(out var world, out var projectiles);
		var target = world.SpawnEntity(TestBlueprints.Unit("t", maxHealth: 100, radius: 10), At(100, 20), ownerPlayerId: 2);

		// Ground target arrival detonates area damage even without direct unit contact.
		var shellId = projectiles.Register("test:groundShell", new ProjectileDef
		{
			DirectDamage = 50,
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)200, Lifetime = (Fixed64)2, HitRadius = (Fixed64)2 },
			Traits =
			[
				new AreaDamageProjectileTrait { Damage = 40, Radius = (Fixed64)40, EdgeDamageRatio = Fixed64.One },
			],
		});
		projectiles.Get(shellId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, UnitId.Invalid,
			ProjectileTarget.Ground(new Vector2d((Fixed64)100, Fixed64.Zero)),
			world.AllocateSimulationId());

		core.Step((Fixed64)0.6);
		Assert.Equal(60, target.Get<HealthComponent>().Health);

		// Expire without ExplodeOnExpire -> no blast.
		var noExpireBlastId = projectiles.Register("test:noExpireBlast", new ProjectileDef
		{
			DirectDamage = 10,
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)200, Lifetime = (Fixed64)0.5, ExplodeOnExpire = false },
			Traits =
			[
				new AreaDamageProjectileTrait { Damage = 25, Radius = (Fixed64)40, EdgeDamageRatio = Fixed64.One },
			],
		});
		projectiles.Get(noExpireBlastId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, UnitId.Invalid,
			ProjectileTarget.None, world.AllocateSimulationId());
		core.Step((Fixed64)0.5);
		Assert.Equal(60, target.Get<HealthComponent>().Health);

		// Expire with ExplodeOnExpire=true -> blasts at expiration point (100, 0).
		var airburstId = projectiles.Register("test:airburst", new ProjectileDef
		{
			DirectDamage = 10,
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)200, Lifetime = (Fixed64)0.5, ExplodeOnExpire = true },
			Traits =
			[
				new AreaDamageProjectileTrait { Damage = 25, Radius = (Fixed64)40, EdgeDamageRatio = Fixed64.One },
			],
		});
		projectiles.Get(airburstId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, UnitId.Invalid,
			ProjectileTarget.None, world.AllocateSimulationId());
		core.Step((Fixed64)0.5);
		Assert.Equal(35, target.Get<HealthComponent>().Health);
	}

	[Fact]
	public void PierceFalloffModesNoneMultiplicativeAndExponentialMatchSpecification()
	{
		AssertPierceMode(PierceFalloffMode.None, [100, 100, 100]);
		AssertPierceMode(PierceFalloffMode.Multiplicative, [100, 50, 25]);
		// With 101 and 0.5:
		// Multiplicative: 101 -> floor(50.5)=50 -> floor(25)=25
		// Exponential: 101 -> floor(101*0.5)=50 -> floor(101*0.25)=25
		// With 10 and 0.6:
		// Multiplicative: 10 -> floor(6)=6 -> floor(3.6)=3
		// Exponential:    10 -> floor(6)=6 -> floor(3.6)=3
		// With 7 and 0.5:
		// Multiplicative: 7 -> floor(3.5)=3 -> floor(1.5)=1
		// Exponential:    7 -> floor(3.5)=3 -> floor(1.75)=1
		// With 100 and 0.9:
		// Multiplicative: 100 -> 90 -> 81
		// Exponential: 100 -> 90 -> 81
		// With 50 and 0.7:
		// Multiplicative: 50 -> 35 -> floor(24.5)=24 -> floor(16.8)=16
		// With 10 and 0.9:
		// Multiplicative: 10 -> 9 -> floor(8.1)=8 -> floor(7.2)=7 -> floor(6.3)=6
		// Exponential:    10 -> 9 -> floor(8.1)=8 -> floor(7.29)=7 -> floor(6.561)=6
		// With 3 and 0.75:
		// Multiplicative: 3 -> floor(2.25)=2 -> floor(1.5)=1 -> floor(0.75)=0
		// Exponential:    3 -> floor(2.25)=2 -> floor(1.6875)=1 -> floor(1.2656)=1
		AssertPierceMode(PierceFalloffMode.Multiplicative, [3, 2, 1, 0], baseDamage: 3, falloff: (Fixed64)0.75);
		AssertPierceMode(PierceFalloffMode.Exponential, [3, 2, 1, 1], baseDamage: 3, falloff: (Fixed64)0.75);
	}

	private static void AssertPierceMode(PierceFalloffMode mode, int[] expectedDamages, int baseDamage = 100, Fixed64? falloff = null)
	{
		using var core = CreateCombatCore(out var world, out var projectiles);
		var targets = new Entity[expectedDamages.Length];
		for (var i = 0; i < targets.Length; i++)
			targets[i] = world.SpawnEntity(TestBlueprints.Unit($"u{i}", maxHealth: 200, radius: 5), At((i + 1) * 50, 0), ownerPlayerId: 2);

		var id = projectiles.Register($"test:pierce:{mode}:{baseDamage}", new ProjectileDef
		{
			DirectDamage = baseDamage,
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)1000, Lifetime = (Fixed64)2 },
			Traits =
			[
				new PierceProjectileTrait
				{
					MaxHits = expectedDamages.Length,
					DamageFalloff = falloff ?? (Fixed64)0.5,
					FalloffMode = mode,
				},
			],
		});
		projectiles.Get(id).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, UnitId.Invalid,
			ProjectileTarget.None, world.AllocateSimulationId());

		core.Step((Fixed64)0.5);

		for (var i = 0; i < targets.Length; i++)
			Assert.Equal(200 - expectedDamages[i], targets[i].Get<HealthComponent>().Health);
	}

	[Fact]
	public void HomingPierceWithPostHitStraightTimeAndRehitCooldownRepiercesSameTarget()
	{
		using var core = CreateCombatCore(out var world, out var projectiles);
		var target = world.SpawnEntity(TestBlueprints.Unit("boss", maxHealth: 200, radius: 12), At(50, 0), ownerPlayerId: 2);
		Assert.True(world.Units.TryGet(target, out var targetId));

		var arrowId = projectiles.Register("test:boomerang", new ProjectileDef
		{
			DirectDamage = 30,
			Delivery = new FlightDeliveryDef
			{
				Speed = (Fixed64)250,
				TurnSpeed = (Fixed64)12,
				Lifetime = (Fixed64)4,
				HitRadius = (Fixed64)4,
			},
			Traits =
			[
				new PierceProjectileTrait
				{
					MaxHits = 2,
					FalloffMode = PierceFalloffMode.None,
					RehitCooldown = (Fixed64)0.4,
					PostHitStraightTime = (Fixed64)0.35,
				},
			],
		});

		var proj = projectiles.Get(arrowId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, UnitId.Invalid,
			ProjectileTarget.FromUnit(targetId, new Vector2d((Fixed64)50, Fixed64.Zero)),
			world.AllocateSimulationId());

		// First ticks: hits boss once, flies straight past while HomingDelayRemaining > 0.
		var sawFirstHit = false;
		var sawMovedPast = false;
		for (var tick = 0; tick < 30; tick++)
		{
			core.Step((Fixed64)0.1);
			var hp = target.Get<HealthComponent>().Health;
			if (hp == 170)
			{
				sawFirstHit = true;
				if (proj.IsAlive() && proj.Get<TransformComponent>().Position.X > (Fixed64)100)
					sawMovedPast = true;
			}
			else if (hp == 140)
			{
				break;
			}
		}

		Assert.True(sawFirstHit);
		Assert.True(sawMovedPast);
		Assert.Equal(140, target.Get<HealthComponent>().Health);
		Assert.True(proj.IsAlive());
		Assert.True(proj.Get<ProjectileComponent>().HasImpacted);
		core.Step((Fixed64)0.1);
		Assert.False(proj.IsAlive());
	}

	[Fact]
	public void ImpactedProjectileKeepsOneTickVisualTailWithImpactAlphaAndDestroysNextTick()
	{
		using var core = CreateCombatCore(out var world, out var projectiles);
		var target = world.SpawnEntity(TestBlueprints.Unit("t", maxHealth: 100, radius: 10), At(60, 0), ownerPlayerId: 2);

		var bulletId = projectiles.Register("test:impactTail", new ProjectileDef
		{
			DirectDamage = 20,
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)100, Lifetime = (Fixed64)2, HitRadius = Fixed64.Zero },
		});
		var proj = projectiles.Get(bulletId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, UnitId.Invalid,
			ProjectileTarget.None, world.AllocateSimulationId());

		// Speed 100 * delta 1.0 = 100px step. Target leading edge is x = 60 - 10 = 50 -> ImpactT = 0.5.
		core.Step((Fixed64)1);

		Assert.Equal(80, target.Get<HealthComponent>().Health);
		Assert.True(proj.IsAlive());

		var tr = proj.Get<TransformComponent>();
		var p = proj.Get<ProjectileComponent>();
		Assert.True(p.HasImpacted);
		Assert.True(FixedMath.Abs(p.ImpactAlpha - (Fixed64)0.5) < (Fixed64)0.01);
		Assert.Equal(Vector2d.Zero, tr.PreviousPosition);
		Assert.True(Vector2d.Approximately(new Vector2d((Fixed64)50, Fixed64.Zero), tr.Position, (Fixed64)0.05));

		// Next tick destroys the visual tail without dealing duplicate damage.
		core.Step((Fixed64)0.1);
		Assert.False(proj.IsAlive());
		Assert.Equal(80, target.Get<HealthComponent>().Health);
	}

	[Fact]
	public void InstantBeamRespectsBlockingPierceAndEffectLifetime()
	{
		using var core = CreateCombatCore(out var world, out var projectiles);
		var front = world.SpawnEntity(TestBlueprints.Unit("front", maxHealth: 100, radius: 10), At(80, 0), ownerPlayerId: 2);
		var back = world.SpawnEntity(TestBlueprints.Unit("back", maxHealth: 100, radius: 10), At(160, 0), ownerPlayerId: 2);

		var singleBeamId = projectiles.Register("test:singleBeam", new ProjectileDef
		{
			DirectDamage = 25,
			Delivery = new InstantDeliveryDef { BeamWidth = (Fixed64)4, BeamDuration = (Fixed64)0.2 },
		});
		ProjectileExecutor.FireInstant(
			world, projectiles, projectiles.Get(singleBeamId),
			Vector2d.Zero, Fixed64.Zero, (Fixed64)250, 1, UnitId.Invalid, ProjectileTarget.None);

		Assert.Equal(75, front.Get<HealthComponent>().Health);
		Assert.Equal(100, back.Get<HealthComponent>().Health);

		var beamQuery = new QueryDescription().WithAll<BeamEffectComponent>();
		BeamEffectComponent beam = default;
		world.World.Query(in beamQuery, (ref BeamEffectComponent b) => beam = b);
		Assert.True(FixedMath.Abs(beam.End.X - (Fixed64)68) < (Fixed64)0.01); // Stopped at front's leading edge (80 - radius 10 - halfWidth 2)

		// Piercing beam with None falloff hits both front and back for full damage.
		var railBeamId = projectiles.Register("test:railBeam", new ProjectileDef
		{
			DirectDamage = 40,
			Delivery = new InstantDeliveryDef { BeamWidth = (Fixed64)4, BeamDuration = (Fixed64)0.2 },
			Traits = [new PierceProjectileTrait { MaxHits = 0, FalloffMode = PierceFalloffMode.None }],
		});
		ProjectileExecutor.FireInstant(
			world, projectiles, projectiles.Get(railBeamId),
			Vector2d.Zero, Fixed64.Zero, (Fixed64)250, 1, UnitId.Invalid, ProjectileTarget.None);

		Assert.Equal(35, front.Get<HealthComponent>().Health);
		Assert.Equal(60, back.Get<HealthComponent>().Health);

		Assert.Equal(2, world.World.CountEntities(in beamQuery));
		core.Step((Fixed64)0.25);
		Assert.Equal(0, world.World.CountEntities(in beamQuery));
	}

	[Fact]
	public void ArcDeliveryHitsConeAndLargeEdgeRespectsMaxTargetsTargetMaskAndCreatesEffect()
	{
		using var core = CreateCombatCore(out var world, out var projectiles);
		var inCone = world.SpawnEntity(TestBlueprints.Unit("inCone", maxHealth: 100, radius: 10), At(50, 0), ownerPlayerId: 2);
		var behind = world.SpawnEntity(TestBlueprints.Unit("behind", maxHealth: 100, radius: 10), At(-50, 0), ownerPlayerId: 2);
		var air = world.SpawnEntity(TestBlueprints.Unit("air", maxHealth: 100, radius: 10, moveType: PassageMask.Air, enableCollision: false), At(40, 0), ownerPlayerId: 2);
		// Large building whose center is outside the 90-degree cone but whose radius overlaps the boundary ray.
		var edgeBuilding = world.SpawnEntity(TestBlueprints.Building("fort", maxHealth: 100, radius: 40), At(40, 65), ownerPlayerId: 2);

		var slashId = projectiles.Register("test:slash", new ProjectileDef
		{
			DirectDamage = 30,
			TargetLayers = SpatialLayer.Ground,
			Delivery = new ArcDeliveryDef
			{
				Radius = (Fixed64)80,
				ArcAngle = Fixed64.Pi / (Fixed64)2,
				MaxTargets = 0,
				EffectDuration = (Fixed64)0.2,
			},
		});

		ProjectileExecutor.FireArc(
			world, projectiles, projectiles.Get(slashId),
			Vector2d.Zero, Fixed64.Zero, (Fixed64)80, 1, UnitId.Invalid, ProjectileTarget.None);

		Assert.Equal(70, inCone.Get<HealthComponent>().Health);
		Assert.Equal(70, edgeBuilding.Get<HealthComponent>().Health);
		Assert.Equal(100, behind.Get<HealthComponent>().Health);
		Assert.Equal(100, air.Get<HealthComponent>().Health);

		var arcQuery = new QueryDescription().WithAll<ArcEffectComponent>();
		Assert.Equal(1, world.World.CountEntities(in arcQuery));

		// MaxTargets=1 hits only closest (inCone at 50 vs edgeBuilding at ~76).
		var singleSlashId = projectiles.Register("test:slash1", new ProjectileDef
		{
			DirectDamage = 10,
			TargetLayers = SpatialLayer.Ground,
			Delivery = new ArcDeliveryDef { Radius = (Fixed64)80, ArcAngle = Fixed64.Pi / (Fixed64)2, MaxTargets = 1 },
		});
		ProjectileExecutor.FireArc(
			world, projectiles, projectiles.Get(singleSlashId),
			Vector2d.Zero, Fixed64.Zero, (Fixed64)80, 1, UnitId.Invalid, ProjectileTarget.None);

		Assert.Equal(60, inCone.Get<HealthComponent>().Health);
		Assert.Equal(70, edgeBuilding.Get<HealthComponent>().Health);

		core.Step((Fixed64)0.25);
		Assert.Equal(0, world.World.CountEntities(in arcQuery));
	}

	[Fact]
	public void SplitProjectileAndCustomActionHandlerWorkAcrossTriggersAndEnforceDepthLimit()
	{
		var recorded = new List<(ProjectileEventTrigger Trigger, string Tag, Vector2d Pos, UnitId DirectHit)>();
		var content = TestBlueprints.CreateAndSeal();
		var catalog = content.GetOrAddExtension(static () => new ProjectileCatalog());
		catalog.RegisterTraitCompiler(new RecordingTraitCompiler(recorded));
		RegisterCombatSystems(content);

		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), content));

		var enemyTop = world.SpawnEntity(TestBlueprints.Unit("top", maxHealth: 100, radius: 12), At(160, 40), ownerPlayerId: 2);
		var enemyBottom = world.SpawnEntity(TestBlueprints.Unit("bot", maxHealth: 100, radius: 12), At(160, -40), ownerPlayerId: 2);
		var directTarget = world.SpawnEntity(TestBlueprints.Unit("mid", maxHealth: 20, radius: 12), At(80, 0), ownerPlayerId: 2);
		Assert.True(world.Units.TryGet(directTarget, out var directId));

		// Parent projectile kills mid (records OnHit + OnDetonate) and splits into 2 child shots hitting top and bottom.
		var clusterId = catalog.Register("test:cluster", new ProjectileDef
		{
			DirectDamage = 20,
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)200, Lifetime = (Fixed64)2 },
			Traits =
			[
				new CustomEventTrait { Trigger = ProjectileEventTrigger.OnHit | ProjectileEventTrigger.OnDetonate, Tag = "parent" },
				new SplitProjectileTrait
				{
					Trigger = ProjectileEventTrigger.OnDetonate,
					Count = 2,
					SpreadAngle = (Fixed64)0.82,
					Projectile = new ProjectileDef
					{
						DirectDamage = 35,
						Delivery = new FlightDeliveryDef { Speed = (Fixed64)200, Lifetime = (Fixed64)2, HitRadius = (Fixed64)6 },
					},
				},
			],
		});

		catalog.Get(clusterId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 1, UnitId.Invalid,
			ProjectileTarget.None, world.AllocateSimulationId());

		core.Step((Fixed64)0.5); // Kills mid and spawns 2 sub-projectiles.
		Assert.Equal(0, directTarget.Get<HealthComponent>().Health);
		Assert.Equal(2, recorded.Count);
		Assert.Equal(ProjectileEventTrigger.OnHit, recorded[0].Trigger);
		Assert.Equal(directId, recorded[0].DirectHit);
		Assert.Equal(ProjectileEventTrigger.OnDetonate, recorded[1].Trigger);

		core.Step((Fixed64)0.6); // Sub-projectiles hit top and bottom.
		Assert.Equal(65, enemyTop.Get<HealthComponent>().Health);
		Assert.Equal(65, enemyBottom.Get<HealthComponent>().Health);

		// Melee arc slash launching a flight sword-wave via SplitProjectileTrait!
		var waveEnemy = world.SpawnEntity(TestBlueprints.Unit("waveTarget", maxHealth: 100, radius: 10), At(200, 0), ownerPlayerId: 2);
		var swordWaveId = catalog.Register("test:swordWaveSlash", new ProjectileDef
		{
			DirectDamage = 15,
			Delivery = new ArcDeliveryDef { Radius = (Fixed64)40, ArcAngle = Fixed64.Pi / (Fixed64)2 },
			Traits =
			[
				new SplitProjectileTrait
				{
					Trigger = ProjectileEventTrigger.OnDetonate,
					Count = 1,
					Projectile = new ProjectileDef
					{
						DirectDamage = 40,
						Delivery = new FlightDeliveryDef { Speed = (Fixed64)400, Lifetime = (Fixed64)1 },
					},
				},
			],
		});
		ProjectileExecutor.FireArc(
			world, catalog, catalog.Get(swordWaveId),
			Vector2d.Zero, Fixed64.Zero, (Fixed64)40, 1, UnitId.Invalid, ProjectileTarget.None);
		core.Step((Fixed64)0.6);
		Assert.Equal(60, waveEnemy.Get<HealthComponent>().Health);

		// Max recursion depth guard rejects excessively nested split definitions.
		ProjectileDef nested = new() { DirectDamage = 1, Delivery = new FlightDeliveryDef() };
		for (var i = 0; i <= ProjectileCatalog.MaxNestedDepth; i++)
		{
			nested = new ProjectileDef
			{
				DirectDamage = 1,
				Delivery = new FlightDeliveryDef(),
				Traits = [new SplitProjectileTrait { Count = 1, Projectile = nested }],
			};
		}

		Assert.Throws<InvalidOperationException>(() => catalog.Register("test:tooDeep", nested));
	}

	[Fact]
	public async Task SnapshotRoundTripPreservesActiveCombatStateAndDeterminism()
	{
		var content = TestBlueprints.CreateAndSeal();
		var catalog = content.GetOrAddExtension(static () => new ProjectileCatalog());
		RegisterCombatSystems(content);

		using var source = new GameCore(content);
		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), content));
		var boss = sourceWorld.SpawnEntity(TestBlueprints.Unit("boss", maxHealth: 200, radius: 12), At(50, 0), ownerPlayerId: 2);
		Assert.True(sourceWorld.Units.TryGet(boss, out var bossId));

		var boomerangId = catalog.Register("snap:boomerang", new ProjectileDef
		{
			DirectDamage = 30,
			Delivery = new FlightDeliveryDef
			{
				Speed = (Fixed64)250,
				TurnSpeed = (Fixed64)12,
				Lifetime = (Fixed64)4,
				HitRadius = (Fixed64)4,
			},
			Traits =
			[
				new PierceProjectileTrait
				{
					MaxHits = 2,
					FalloffMode = PierceFalloffMode.None,
					RehitCooldown = (Fixed64)0.4,
					PostHitStraightTime = (Fixed64)0.35,
				},
			],
		});
		catalog.Get(boomerangId).CreateFlightEntity(
			sourceWorld.World, Vector2d.Zero, Fixed64.Zero, 1, UnitId.Invalid,
			ProjectileTarget.FromUnit(bossId, new Vector2d((Fixed64)50, Fixed64.Zero)),
			sourceWorld.AllocateSimulationId());

		var beamId = catalog.Register("snap:beam", new ProjectileDef
		{
			DirectDamage = 1,
			Delivery = new InstantDeliveryDef { BeamDuration = (Fixed64)0.5 },
		});
		catalog.Get(beamId).CreateBeamEffect(sourceWorld.World, Vector2d.Zero, new Vector2d((Fixed64)50, Fixed64.Zero), sourceWorld.AllocateSimulationId());

		var arcId = catalog.Register("snap:arc", new ProjectileDef
		{
			DirectDamage = 1,
			Delivery = new ArcDeliveryDef { Radius = (Fixed64)60, EffectDuration = (Fixed64)0.5 },
		});
		catalog.Get(arcId).CreateArcEffect(sourceWorld.World, Vector2d.Zero, Fixed64.Zero, (Fixed64)60, sourceWorld.AllocateSimulationId());

		// Advance past first pierce so HomingDelayRemaining and RehitCooldown lockout are actively non-zero.
		source.Step((Fixed64)0.2);
		source.Step((Fixed64)0.1);

		source.Pause();
		var hashBefore = GameSnapshot.ComputeStateHash(source);
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, content, TestContext.Current.CancellationToken);

		using var target = new GameCore(content);
		target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Equal(hashBefore, GameSnapshot.ComputeStateHash(target));

		source.Resume();
		target.Resume();
		for (var i = 0; i < 20; i++)
		{
			source.Step((Fixed64)0.1);
			target.Step((Fixed64)0.1);
		}

		source.Pause();
		target.Pause();
		Assert.Equal(GameSnapshot.ComputeStateHash(source), GameSnapshot.ComputeStateHash(target));
	}

	[Fact]
	public void VerticalMissileDeliveryDeserializesFromJson()
	{
		_content.Schema.RegisterType(typeof(EntityDef));
		_content.Schema.RegisterType(typeof(TurretsTrait));
		_content.Schema.RegisterType(typeof(VerticalMissileDeliveryDef));
		_content.Schema.RegisterType(typeof(AreaDamageProjectileTrait));
		_content.Schema.RegisterConverter(new Fixed64Converter());
		_content.Schema.RegisterConverter(new Vector2DConverter());

		var json = """
		           {
		           	"type": "entity",
		           	"id": "vlsCrawler",
		           	"maxHealth": 500,
		           	"texture": "Textures/Units/crawler",
		           	"traits": [
		           		{
		           			"type": "turretsTrait",
		           			"turrets": [
		           				{
		           					"offset": [-16, 0],
		           					"range": 280.0,
		           					"delay": 2.0,
		           					"projectile": {
		           						"directDamage": 40,
		           						"texture": "Textures/Bullets/bullets#missile",
		           						"delivery": {
		           							"type": "verticalMissile",
		           							"speed": 260.0,
		           							"launchSpeed": 16.0,
		           							"turnSpeed": 6.5,
		           							"ascentDuration": 0.35,
		           							"diveDistance": 72.0,
		           							"lifetime": 3.5,
		           							"hitRadius": 6.0,
		           							"explodeOnExpire": true
		           						}
		           					}
		           				}
		           			]
		           		}
		           	]
		           }
		           """;

		var entity = Assert.IsType<EntityDef>(ContentSerializer.Deserialize<ContentDef>(json, _content.Schema));
		var turret = Assert.Single(Assert.Single(entity.Traits.OfType<TurretsTrait>()).Turrets);
		var delivery = Assert.IsType<VerticalMissileDeliveryDef>(turret.Projectile!.Delivery);
		Assert.Equal((Fixed64)260, delivery.Speed);
		Assert.Equal((Fixed64)16, delivery.LaunchSpeed);
		Assert.Equal((Fixed64)6.5, delivery.TurnSpeed);
		Assert.Equal((Fixed64)0.35, delivery.AscentDuration);
		Assert.Equal((Fixed64)72, delivery.DiveDistance);
		Assert.Equal((Fixed64)3.5, delivery.Lifetime);
		Assert.Equal((Fixed64)6, delivery.HitRadius);
		Assert.True(delivery.ExplodeOnExpire);
	}

	[Fact]
	public void VerticalMissileLaunchesOmnidirectionallySkipsBlockerAndHitsLockedTarget()
	{
		using var core = CreateCombatCore(out var world, out _);
		var launcherDef = CreateTurretedUnit("vls", new TurretDef
		{
			Offset = Vector2d.Zero,
			MuzzleOffset = Vector2d.Zero,
			LockToHost = false,
			CanFireWhileMoving = true,
			TurnSpeed = Fixed64.Zero,
			Range = (Fixed64)320,
			Delay = (Fixed64)5.0,
			Projectile = new ProjectileDef
			{
				DirectDamage = 40,
				Delivery = new VerticalMissileDeliveryDef
				{
					Speed = (Fixed64)260,
					LaunchSpeed = (Fixed64)16,
					TurnSpeed = (Fixed64)10,
					AscentDuration = (Fixed64)0.3,
					DiveDistance = (Fixed64)70,
					Lifetime = (Fixed64)3.0,
					HitRadius = (Fixed64)6,
					ExplodeOnExpire = true,
				},
			},
		});
		var dummyDef = new EntityDef("dummy") { MaxHealth = 100, Radius = 12, Texture = "unit" };

		// Launcher faces +X (0 rad). Enemy target is behind at -X (180 deg) with a blocker directly between them.
		var launcher = world.SpawnEntity(launcherDef, At(300, 100), 1);
		var blocker = world.SpawnEntity(dummyDef, At(200, 100), 2);
		var target = world.SpawnEntity(dummyDef, At(100, 100), 2);

		// Lock target explicitly so we test non-blocking flight right past the closer blocker.
		Assert.True(world.Units.TryGet(target, out var targetUnitId));
		var turret = Assert.Single(TurretHierarchy.GetOrCreate(world).GetChildren(world, launcher));
		var aim = turret.Get<TurretAimComponent>();
		aim.Target = ProjectileTarget.FromUnit(targetUnitId, target.Get<TransformComponent>().Position);
		turret.Set(aim);

		core.Step((Fixed64)0.1);

		// Hull must NOT rotate to aim; missile spawns straight out of VLS.
		Assert.Equal(Fixed64.Zero, launcher.Get<TransformComponent>().Rotation);
		Assert.Equal(Fixed64.Zero, turret.Get<TransformComponent>().Rotation);

		var missileQuery = new QueryDescription().WithAll<ProjectileComponent, VerticalMissileComponent>();
		Assert.Equal(1, world.World.CountEntities(in missileQuery));

		// Step forward through ascent -> cruise -> dive -> impact.
		for (var i = 0; i < 30; i++)
			core.Step((Fixed64)0.1);

		Assert.Equal(100, blocker.Get<HealthComponent>().Health);
		Assert.Equal(60, target.Get<HealthComponent>().Health);
	}

	[Fact]
	public void VerticalMissileDetonatesAreaDamageAtLastKnownPositionWhenTargetDiesMidFlight()
	{
		using var core = CreateCombatCore(out var world, out var catalog);
		var missileId = catalog.Register("vls:deadTarget", new ProjectileDef
		{
			DirectDamage = 40,
			Delivery = new VerticalMissileDeliveryDef
			{
				Speed = (Fixed64)200,
				LaunchSpeed = (Fixed64)16,
				TurnSpeed = (Fixed64)10,
				AscentDuration = (Fixed64)0.2,
				DiveDistance = (Fixed64)60,
				Lifetime = (Fixed64)3.0,
				HitRadius = (Fixed64)6,
			},
			Traits =
			[
				new AreaDamageProjectileTrait
				{
					Damage = 20,
					Radius = (Fixed64)40,
					EdgeDamageRatio = Fixed64.One,
					FriendlyFire = false,
				},
			],
		});

		var dummyDef = new EntityDef("dummy") { MaxHealth = 100, Radius = 10, Texture = "unit" };
		var target = world.SpawnEntity(dummyDef, At(200, 100), 2);
		var bystander = world.SpawnEntity(dummyDef, At(210, 100), 2);

		Assert.True(world.Units.TryGet(target, out var targetUnitId));
		catalog.Get(missileId).CreateVerticalMissileEntity(
			world.World,
			new Vector2d((Fixed64)100, (Fixed64)100),
			Fixed64.Zero,
			ownerPlayerId: 1,
			sourceUnitId: UnitId.Invalid,
			ProjectileTarget.FromUnit(targetUnitId, target.Get<TransformComponent>().Position),
			world.AllocateSimulationId());

		// Advance one tick so missile begins ascending, then kill target mid-flight.
		core.Step((Fixed64)0.1);
		target.Set(new HealthComponent { Health = 0 });

		for (var i = 0; i < 20; i++)
			core.Step((Fixed64)0.1);

		Assert.Equal(80, bystander.Get<HealthComponent>().Health);
	}

	[Fact]
	public async Task VerticalMissileSnapshotRoundTripPreservesStateHashAndFlightTrajectory()
	{
		var content = TestBlueprints.CreateAndSeal();
		var catalog = content.GetOrAddExtension(static () => new ProjectileCatalog());
		RegisterCombatSystems(content);

		var missileId = catalog.Register("vls:snapshot", new ProjectileDef
		{
			DirectDamage = 40,
			Delivery = new VerticalMissileDeliveryDef
			{
				Speed = (Fixed64)240,
				LaunchSpeed = (Fixed64)16,
				TurnSpeed = (Fixed64)8,
				AscentDuration = (Fixed64)0.35,
				DiveDistance = (Fixed64)72,
				Lifetime = (Fixed64)3.5,
				HitRadius = (Fixed64)6,
			},
		});

		using var source = new GameCore(content);
		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), content));
		var dummyDef = new EntityDef("dummy") { MaxHealth = 100, Radius = 10, Texture = "unit" };
		var targetUnit = sourceWorld.SpawnEntity(dummyDef, At(260, 140), 2);

		Assert.True(sourceWorld.Units.TryGet(targetUnit, out var targetUnitId));
		catalog.Get(missileId).CreateVerticalMissileEntity(
			sourceWorld.World,
			new Vector2d((Fixed64)80, (Fixed64)100),
			Fixed64.Zero,
			ownerPlayerId: 1,
			sourceUnitId: UnitId.Invalid,
			ProjectileTarget.FromUnit(targetUnitId, targetUnit.Get<TransformComponent>().Position),
			sourceWorld.AllocateSimulationId());

		// Capture mid-ascent.
		source.Step((Fixed64)0.2);
		source.Pause();
		var hashBefore = GameSnapshot.ComputeStateHash(source);
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, content, TestContext.Current.CancellationToken);

		using var target = new GameCore(content);
		target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Equal(hashBefore, GameSnapshot.ComputeStateHash(target));

		source.Resume();
		target.Resume();
		for (var i = 0; i < 20; i++)
		{
			source.Step((Fixed64)0.1);
			target.Step((Fixed64)0.1);
		}

		source.Pause();
		target.Pause();
		Assert.Equal(GameSnapshot.ComputeStateHash(source), GameSnapshot.ComputeStateHash(target));
	}

	private static GameCore CreateCombatCore(out GameWorld world, out ProjectileCatalog catalog)
	{
		var content = TestBlueprints.CreateAndSeal();
		catalog = content.GetOrAddExtension(static () => new ProjectileCatalog());
		RegisterCombatSystems(content);
		var core = new GameCore(content);
		world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), content));
		return core;
	}

	private static void RegisterCombatSystems(GameContent content)
	{
		content.Systems.RegisterLifecycleListener(new TurretLifecycleListener());
		content.Systems.RegisterFrameSystem(new PreviousTransformFrameSystem());
		content.Systems.RegisterFrameSystem(new TurretTransformSystem());
		content.Systems.RegisterFrameSystem(new UnitSpatialIndexSystem());
		content.Systems.RegisterFrameSystem(new TurretAimSystem());
		content.Systems.RegisterFrameSystem(new TurretFireSystem());
		content.Systems.RegisterFrameSystem(new ProjectileSystem());
		content.Systems.RegisterFrameSystem(new EffectLifetimeSystem());
	}

	private static EntityDef CreateTurretedUnit(string id, params TurretDef[] turrets)
		=> new(id)
		{
			MaxHealth = 100,
			Texture = "unit",
			Traits = [new TurretsTrait { Turrets = [.. turrets] }],
		};

	private static TransformComponent At(int x, int y)
	{
		var pos = new Vector2d((Fixed64)x, (Fixed64)y);
		return new TransformComponent { Position = pos, PreviousPosition = pos };
	}
}
