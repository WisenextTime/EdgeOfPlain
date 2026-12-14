using System;
using EdgeOfPlain.Core.Content.Behaviors.Applier;
using EdgeOfPlain.Core.Content.Behaviors.Systems;
using EdgeOfPlain.Core.Content.TraitBinders;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Definitions.Traits;
using EdgeOfPlain.Core.Framework.Mods;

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
	];

	public override void InitMod(ModContext context)
	{
		context.AddTraitBinder(new MovementTraitBinder());
		context.AddTraitBinder(new BuildingTraitBinder());

		context.AddQueue(new EntityDeathQueueSystem());

		context.AddApplier(new SpawnEntityApplier());
		context.AddApplier(new DeleteEntityApplier());
		var pathfinding = new PathfindingSystem();
		context.AddApplier(pathfinding);

		context.AddFrameSystem(new PreviousTransformFrameSystem());
		var movement = new MovementSystem(pathfinding);
		context.AddFrameSystem(movement);
		
		context.AddIcon("Textures/Icons/emoji");
	}
}
