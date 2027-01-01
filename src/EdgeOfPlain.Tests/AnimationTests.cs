using System.Drawing;
using System.Threading.Tasks;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Animations;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Definitions.Animations;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using EdgeOfPlain.Core.Mods.Loading;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class AnimationTests
{
	[Fact]
	public void AnimationBlueprintCompilesRepeatedFramesToSpriteRectangles()
	{
		var catalog = new AnimationCatalog();
		var id = catalog.Register("infantry", CreateInfantryAnimationTrait());
		var bp = catalog.Get(id);

		Assert.Equal(24, bp.FrameWidth);
		Assert.Equal(24, bp.FrameHeight);
		Assert.NotNull(bp.Idle);
		Assert.NotNull(bp.Move);
		Assert.NotNull(bp.Attack);

		// Move sequence is [0, 1, 0, 2]
		Assert.Equal(
			[
				new Rectangle(0, 0, 24, 24),
				new Rectangle(24, 0, 24, 24),
				new Rectangle(0, 0, 24, 24),
				new Rectangle(48, 0, 24, 24),
			],
			bp.Move.Sprite.Frames);

		Assert.Equal(0, bp.Move.GetSpriteFrameIndex((Fixed64)0.0));
		Assert.Equal(1, bp.Move.GetSpriteFrameIndex((Fixed64)0.15));
		Assert.Equal(0, bp.Move.GetSpriteFrameIndex((Fixed64)0.30));
		Assert.Equal(2, bp.Move.GetSpriteFrameIndex((Fixed64)0.45));
		Assert.Equal(0, bp.Move.GetSpriteFrameIndex((Fixed64)0.60)); // loops back

		// Attack is single frame 3, non-looping
		Assert.Equal(new Rectangle(72, 0, 24, 24), bp.Attack.GetFrameRectangle((Fixed64)0.0));
		Assert.Equal(3, bp.Attack.GetSpriteFrameIndex((Fixed64)5.0));
	}

	[Fact]
	public void AnimationSystemTransitionsIdleMoveIdle()
	{
		var content = TestBlueprints.CreateAndSeal();
		content.Systems.RegisterFrameSystem(new AnimationSystem());
		var animations = content.GetOrAddExtension(static () => new AnimationCatalog());

		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(8, 8), content));

		var def = TestBlueprints.Unit("infantry", maxHealth: 50, maxVelocity: 32, radius: 10);
		def.Traits.Add(CreateInfantryAnimationTrait());
		var unit = world.SpawnEntity(def, new TransformComponent(), ownerPlayerId: 1);

		var bp = animations.Get(unit.Get<AnimationComponent>().AnimationSetId);

		// Stationary -> Idle (frame 0)
		core.Step((Fixed64)0.15);
		var anim = unit.Get<AnimationComponent>();
		Assert.Equal(AnimationState.Idle, anim.State);
		Assert.True(bp.TryResolveSprite(in anim, Fixed64.Zero, out var sprite, out var time));
		Assert.Equal(new Rectangle(0, 0, 24, 24), sprite.GetFrame(time));

		// Start moving -> Move cycles 0, 1, 0, 2, 0
		var vel = unit.Get<VelocityComponent>();
		vel.Velocity = (Fixed64)20;
		unit.Set(vel);

		core.Step((Fixed64)0.15); // transitions to Move, StateTime = 0 -> frame 0
		anim = unit.Get<AnimationComponent>();
		Assert.Equal(AnimationState.Move, anim.State);
		Assert.Equal(0, bp.Move!.GetSpriteFrameIndex(anim.StateTime));

		core.Step((Fixed64)0.15); // StateTime = 0.15 -> frame 1
		Assert.Equal(1, bp.Move.GetSpriteFrameIndex(unit.Get<AnimationComponent>().StateTime));

		core.Step((Fixed64)0.15); // StateTime = 0.30 -> frame 0
		Assert.Equal(0, bp.Move.GetSpriteFrameIndex(unit.Get<AnimationComponent>().StateTime));

		core.Step((Fixed64)0.15); // StateTime = 0.45 -> frame 2
		Assert.Equal(2, bp.Move.GetSpriteFrameIndex(unit.Get<AnimationComponent>().StateTime));

		core.Step((Fixed64)0.15); // StateTime = 0.60 -> frame 0 (loop)
		Assert.Equal(0, bp.Move.GetSpriteFrameIndex(unit.Get<AnimationComponent>().StateTime));

		// Stop moving -> back to Idle (frame 0)
		vel.Velocity = Fixed64.Zero;
		unit.Set(vel);
		core.Step((Fixed64)0.15);
		anim = unit.Get<AnimationComponent>();
		Assert.Equal(AnimationState.Idle, anim.State);
		Assert.Equal(0, bp.Idle!.GetSpriteFrameIndex(anim.StateTime));
	}

	[Fact]
	public void TestInfantryFiresFromMuzzleTriggersAttackAnimationAndReturnsToIdle()
	{
		var content = TestBlueprints.CreateAndSeal();

		content.Systems.RegisterLifecycleListener(new TurretLifecycleListener());
		content.Systems.RegisterFrameSystem(new PreviousTransformFrameSystem());
		content.Systems.RegisterFrameSystem(new TurretTransformSystem());
		content.Systems.RegisterFrameSystem(new UnitSpatialIndexSystem());
		content.Systems.RegisterFrameSystem(new TurretAimSystem());
		content.Systems.RegisterFrameSystem(new AnimationSystem());
		content.Systems.RegisterFrameSystem(new TurretFireSystem());
		content.Systems.RegisterFrameSystem(new ProjectileSystem());
		content.Systems.RegisterFrameSystem(new EffectLifetimeSystem());

		var infantryDef = TestBlueprints.Unit("testInfantry", maxHealth: 50, maxVelocity: 32, acceleration: 16,
			rotationalVelocity: 5, radius: 10);
		infantryDef.Traits.Add(new VisionTrait { Range = (Fixed64)256 });
		infantryDef.Traits.Add(new TurretsTrait
		{
			Turrets =
			[
				new TurretDef
				{
					MuzzleOffset = new Vector2d((Fixed64)9, (Fixed64)2.5),
					LockToHost = true,
					CanFireWhileMoving = false,
					TurnSpeed = (Fixed64)10,
					Range = (Fixed64)160,
					Delay = (Fixed64)0.1,
					Projectile = new ProjectileDef
					{
						DirectDamage = 2,
						Texture = "Textures/Bullets/bullets#rifle",
						Delivery = new FlightDeliveryDef
						{
							Speed = (Fixed64)420,
							TurnSpeed = Fixed64.Zero,
							Lifetime = (Fixed64)0.5,
							HitRadius = (Fixed64)2,
						},
					},
				},
			],
		});
		infantryDef.Traits.Add(CreateInfantryAnimationTrait());
		var animations = content.GetOrAddExtension(static () => new AnimationCatalog());

		using var core = new GameCore(content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), content));

		var infantryPos = new Vector2d((Fixed64)100, (Fixed64)100);
		var infantry = world.SpawnEntity(infantryDef, new TransformComponent
		{
			Position = infantryPos,
			PreviousPosition = infantryPos,
			Rotation = Fixed64.Zero,
			PreviousRotation = Fixed64.Zero,
		}, ownerPlayerId: 1);
		var enemy = world.SpawnEntity(TestBlueprints.Unit("enemy", maxHealth: 50, radius: 10), new TransformComponent
		{
			Position = new Vector2d((Fixed64)200, (Fixed64)100),
			PreviousPosition = new Vector2d((Fixed64)200, (Fixed64)100),
		}, ownerPlayerId: 2);

		var bp = animations.Get(infantry.Get<AnimationComponent>().AnimationSetId);

		// First 0.1s tick: no warmup, fires immediately from muzzle (109, 102.5).
		core.Step((Fixed64)0.1);
		var anim = infantry.Get<AnimationComponent>();
		Assert.Equal(AnimationState.Attack, anim.State);
		Assert.True(bp.TryResolveSprite(in anim, Fixed64.Zero, out var attackSprite, out var attackTime));
		Assert.Equal(new Rectangle(72, 0, 24, 24), attackSprite.GetFrame(attackTime));

		var projQuery = new QueryDescription().WithAll<TransformComponent, ProjectileComponent>();
		var foundBullet = false;
		world.World.Query(in projQuery, (ref TransformComponent tr) =>
		{
			foundBullet = true;
			Assert.True(Vector2d.Approximately(
				new Vector2d((Fixed64)109, (Fixed64)102.5),
				tr.PreviousPosition,
				(Fixed64)0.01));
		});
		Assert.True(foundBullet);

		// Tick 2: bullet #1 hits enemy (directDamage = 2, HP 50 -> 48) while infantry stays in Attack.
		core.Step((Fixed64)0.1);
		Assert.Equal(AnimationState.Attack, infantry.Get<AnimationComponent>().State);
		Assert.Equal(48, enemy.Get<HealthComponent>().Health);

		// Remove the target so continuous re-firing (delay = 0.1s) stops refreshing AttackRemaining.
		world.DestroyEntity(enemy);
		core.Step((Fixed64)0.1); // AttackRemaining: 0.05, still Attack
		Assert.Equal(AnimationState.Attack, infantry.Get<AnimationComponent>().State);

		core.Step((Fixed64)0.1); // AttackRemaining expires -> returns to Idle
		Assert.Equal(AnimationState.Idle, infantry.Get<AnimationComponent>().State);
	}

	[Fact]
	public async Task GameSnapshotPreservesAnimationStateAndTimers()
	{
		var content = TestBlueprints.CreateAndSeal();
		content.Systems.RegisterFrameSystem(new AnimationSystem());

		using var source = new GameCore(content);
		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(8, 8), content));
		var def = TestBlueprints.Unit("infantry", maxHealth: 50, radius: 10);
		def.Traits.Add(CreateInfantryAnimationTrait());
		var unit = sourceWorld.SpawnEntity(def, new TransformComponent(), ownerPlayerId: 1);

		var anim = unit.Get<AnimationComponent>();
		anim.State = AnimationState.Attack;
		anim.StateTime = (Fixed64)0.05;
		anim.AttackRemaining = (Fixed64)0.1;
		unit.Set(anim);

		source.Pause();
		var hashBefore = GameSnapshot.ComputeStateHash(source);
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, content, TestContext.Current.CancellationToken);

		using var target = new GameCore(content);
		var restoredWorld = target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Equal(hashBefore, GameSnapshot.ComputeStateHash(target));

		var restoredQuery = new QueryDescription().WithAll<AnimationComponent>();
		var count = 0;
		restoredWorld.World.Query(in restoredQuery, (ref AnimationComponent restored) =>
		{
			count++;
			Assert.Equal(AnimationState.Attack, restored.State);
			Assert.Equal((Fixed64)0.05, restored.StateTime);
			Assert.Equal((Fixed64)0.1, restored.AttackRemaining);
		});
		Assert.Equal(1, count);
	}

	[Fact]
	public void UnitTurningInPlacePlaysMoveAnimationAndReturnsToIdleWhenAligned()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
		});

		using var core = new GameCore(session.Content);
		var walkableMap = new Map(16, 16);
		walkableMap.Tilesets.Add(new TileSetData { TileSet = "base:tileset/testTile", FirstGid = 1 });
		for (var y = 0; y < 16; y++)
		for (var x = 0; x < 16; x++)
			walkableMap.Tiles[x, y] = 1;

		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(walkableMap, session.Content));
		var turningUnitDef = TestBlueprints.Unit("turningUnit", maxVelocity: 18, acceleration: 5,
			rotationalVelocity: 1, alignBeforeTurn: true, radius: 38);
		turningUnitDef.Traits.Add(CreateInfantryAnimationTrait());

		var startPos = new Vector2d((Fixed64)200, (Fixed64)200);
		var unit = world.SpawnEntity(turningUnitDef, new TransformComponent
		{
			Position = startPos,
			PreviousPosition = startPos,
			Rotation = Fixed64.Zero,
			PreviousRotation = Fixed64.Zero,
		}, ownerPlayerId: 0);

		var handle = new EntityHandle(unit);
		world.Pathfinding.ComputePath(handle, (6, 2), true);

		// While alignBeforeTurn rotates the unit in place, velocity stays 0 but Move animation must play.
		core.Step((Fixed64)0.1);
		Assert.Equal(Fixed64.Zero, unit.Get<VelocityComponent>().Velocity);
		Assert.NotEqual(Fixed64.Zero, unit.Get<TransformComponent>().Rotation);
		Assert.Equal(AnimationState.Move, unit.Get<AnimationComponent>().State);

		core.Step((Fixed64)0.1);
		Assert.Equal(AnimationState.Move, unit.Get<AnimationComponent>().State);
		Assert.True(unit.Get<AnimationComponent>().StateTime > Fixed64.Zero);

		// Once path is cleared and rotation stops, the unit returns to Idle.
		world.Pathfinding.ClearPath(handle);
		var vel = unit.Get<VelocityComponent>();
		vel.Velocity = Fixed64.Zero;
		unit.Set(vel);
		core.Step((Fixed64)0.1);
		Assert.Equal(AnimationState.Idle, unit.Get<AnimationComponent>().State);
	}

	private static AnimationTrait CreateInfantryAnimationTrait() => new()
	{
		FrameWidth = 24,
		FrameHeight = 24,
		Columns = 4,
		Clips = new(System.StringComparer.OrdinalIgnoreCase)
		{
			["idle"] = new AnimationClipDef { Frames = [0], FrameDuration = (Fixed64)0.2, Loop = true },
			["move"] = new AnimationClipDef { Frames = [0, 1, 0, 2], FrameDuration = (Fixed64)0.15, Loop = true },
			["attack"] = new AnimationClipDef { Frames = [3], FrameDuration = (Fixed64)0.15, Loop = false },
		},
	};
}
