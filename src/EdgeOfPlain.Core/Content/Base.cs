using System;
using EdgeOfPlain.Core.Content.Commands;
using EdgeOfPlain.Core.Content.Systems;
using EdgeOfPlain.Core.Content.TraitBinders;
using EdgeOfPlain.Core.Content.Triggers.Actions;
using EdgeOfPlain.Core.Content.Triggers.Conditions;
using EdgeOfPlain.Core.Content.Turrets;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Definitions.Traits;
using EdgeOfPlain.Core.Definitions.Turrets;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Mods;

namespace EdgeOfPlain.Core.Content;

public class Base : Mod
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

		context.AddMapSchemaType<PointRegionShapeDef>();
		context.AddMapSchemaType<RectRegionShapeDef>();
		context.AddMapSchemaType<CircleRegionShapeDef>();
		context.AddMapSchemaType<MapStartEventDef>();
		context.AddMapSchemaType<NeverEventDef>();
		context.AddMapSchemaType<EveryTickEventDef>();
		context.AddMapSchemaType<EnterEventDef>();
		context.AddMapSchemaType<ExitEventDef>();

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
		var pathfinding = new PathfindingSystem();
		context.AddApplier(pathfinding);
		
		context.AddFrameSystem(new PreviousTransformFrameSystem());
		var movement = new MovementSystem(pathfinding);
		context.AddFrameSystem(movement);
		context.AddFrameSystem(new TurretTransformSystem());
	}

	private static void RegisterTraits(ModContext context)
	{
		context.AddTraitBinder(new MovementTraitBinder());
		context.AddTraitBinder(new BuildingTraitBinder());
		context.AddTraitBinder(new TurretsTraitBinder());
	}
}
