using System;
using EdgeOfPlain.Content.Base.Animations;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Locomotion;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Content.Base.TraitBinders;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Content.Base.Triggers.Conditions;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Core.Mods;

namespace EdgeOfPlain.Content.Base;

public class BaseMod : Mod
{
	public override ModInfo ModInfo { get; } = new("base", new Version(1, 0, 0), "WisenextTime", "The base pack of game.");

	public override Type[]? RegisterTypes { get; protected set; } =
	[
		typeof(TerrainDef),
		typeof(TilesetDef),
		typeof(TileRendererDef),
		typeof(EntityDef),
		typeof(FactionDef),
		typeof(ResourceDef),
		typeof(BuildingTrait),
		typeof(MovementTrait),
		typeof(TurretsTrait),
		typeof(AnimationTrait),
		typeof(VisionTrait),
		typeof(FlightDeliveryDef),
		typeof(InstantDeliveryDef),
		typeof(ArcDeliveryDef),
		typeof(VerticalMissileDeliveryDef),
		typeof(PierceProjectileTrait),
		typeof(AreaDamageProjectileTrait),
		typeof(SplitProjectileTrait),
	];

	public override void InitMod(ModContext context)
	{
		RegisterTriggerSchema(context);
		RegisterCommands(context);
		RegisterTraits(context);
		
		context.AddIcon("Textures/Icons/emoji");
	}

	internal static void RegisterTriggerSchema(ModContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		context.Content.Schema.RegisterConverter(new TriggerComparisonConverter(context.Content.Localization));
		context.AddTriggerCondition(new VariableCompareConditionCompiler());
		context.AddTriggerAction(new SpawnUnitActionCompiler());
		context.AddTriggerAction(new PlayerSpawnPointActionCompiler());
		context.AddTriggerAction(new SetVariableActionCompiler());
		context.AddTriggerAction(new CallTriggerActionCompiler());
	}

	private static void RegisterCommands(ModContext context)
	{
		context.AddQueue(new EntityDeathQueueSystem());
		
		context.AddApplier(new SpawnEntityApplier());
		context.AddApplier(new DeleteEntityApplier());
		context.AddApplier(new WaypointCommandApplier());
		context.AddApplier(new SetLocomotionModeCommandApplier());
		context.AddApplier(new SetFogOfWarCommandApplier());
		context.AddEntityLifecycle(new TurretLifecycleListener());
		context.AddEntityLifecycle(new FogOfWarLifecycleListener());
		context.AddSnapshotParticipant(new FogOfWarSnapshotParticipant());

		context.AddFrameSystem(new PreviousTransformFrameSystem());
		context.AddFrameSystem(new LocomotionSystem());
		context.AddFrameSystem(new AttackOrderSystem());
		context.AddFrameSystem(static _ => new MovementSystem());
		context.AddFrameSystem(new TurretTransformSystem());
		context.AddFrameSystem(new UnitSpatialIndexSystem());
		context.AddFrameSystem(new FogOfWarSystem());
		context.AddFrameSystem(new TurretAimSystem());
		context.AddFrameSystem(new AnimationSystem());
		context.AddFrameSystem(new TurretFireSystem());
		context.AddFrameSystem(new ProjectileSystem());
		context.AddFrameSystem(new EffectLifetimeSystem());
	}

	private static void RegisterTraits(ModContext context)
	{
		context.RegisterComponent<VelocityComponent>();
		context.RegisterComponent<LocomotionStateComponent>();
		context.RegisterComponent<BuildingComponent>();
		context.RegisterComponent<VisionComponent>();
		context.RegisterComponent<CombatOrderComponent>();
		context.RegisterComponent<TurretHostComponent>();
		context.RegisterComponent<TurretMountComponent>();
		context.RegisterComponent<TurretAimComponent>();
		context.RegisterComponent<TurretWeaponComponent>();
		context.RegisterComponent<ProjectileComponent>();
		context.RegisterComponent<VerticalMissileComponent>();
		context.RegisterComponent<PierceComponent>();
		context.RegisterComponent<AreaDamageComponent>();
		context.RegisterComponent<BeamEffectComponent>();
		context.RegisterComponent<ArcEffectComponent>();
		context.RegisterComponent<AnimationComponent>();

		var locomotion = context.Content.GetOrAddExtension(static () => new LocomotionCatalog());
		var projectiles = context.Content.GetOrAddExtension(static () => new ProjectileCatalog());
		var turretVisuals = context.Content.GetOrAddExtension(static () => new TurretVisualCatalog());
		var animations = context.Content.GetOrAddExtension(static () => new AnimationCatalog());
		context.AddTraitBinder(new MovementTraitBinder(locomotion));
		context.AddTraitBinder(new BuildingTraitBinder());
		context.AddTraitBinder(new VisionTraitBinder());
		context.AddTraitBinder(new TurretsTraitBinder(projectiles, turretVisuals));
		context.AddTraitBinder(new AnimationTraitBinder(animations));
	}
}
