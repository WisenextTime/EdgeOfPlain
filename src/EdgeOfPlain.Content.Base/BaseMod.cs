using System;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Content.Base.TraitBinders;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Content.Base.Triggers.Conditions;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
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
		typeof(ResourceDef),
		typeof(BuildingTrait),
		typeof(MovementTrait),
		typeof(TurretsTrait),
		typeof(FlightDeliveryDef),
		typeof(InstantDeliveryDef),
		typeof(PierceProjectileTrait),
		typeof(AreaDamageProjectileTrait),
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
		context.AddTriggerAction(new SetVariableActionCompiler());
		context.AddTriggerAction(new CallTriggerActionCompiler());
	}

	private static void RegisterCommands(ModContext context)
	{
		context.AddQueue(new EntityDeathQueueSystem());
		
		context.AddApplier(new SpawnEntityApplier());
		context.AddApplier(new DeleteEntityApplier());
		context.AddApplier(new WaypointCommandApplier());
		context.AddEntityLifecycle(new TurretLifecycleListener());

		context.AddFrameSystem(new PreviousTransformFrameSystem());
		context.AddFrameSystem(static _ => new MovementSystem());
		context.AddFrameSystem(new TurretTransformSystem());
	}

	private static void RegisterTraits(ModContext context)
	{
		context.RegisterComponent<VelocityComponent>();
		context.RegisterComponent<BuildingComponent>();
		context.RegisterComponent<TurretHostComponent>();
		context.RegisterComponent<TurretMountComponent>();
		context.RegisterComponent<TurretAimComponent>();
		context.RegisterComponent<TurretWeaponComponent>();
		context.RegisterComponent<ProjectileComponent>();
		context.RegisterComponent<PierceComponent>();
		context.RegisterComponent<AreaDamageComponent>();
		context.RegisterComponent<BeamEffectComponent>();

		var projectiles = context.Content.GetOrAddExtension(static () => new ProjectileCatalog());
		context.AddTraitBinder(new MovementTraitBinder());
		context.AddTraitBinder(new BuildingTraitBinder());
		context.AddTraitBinder(new TurretsTraitBinder(projectiles));
	}
}
