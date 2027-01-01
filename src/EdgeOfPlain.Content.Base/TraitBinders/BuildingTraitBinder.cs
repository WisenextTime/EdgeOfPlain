using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.TraitBinders;

public sealed class BuildingTraitBinder : ITraitBinder<BuildingTrait>
{
	public void Contribute(EntityDef entityDef, BuildingTrait traitDef, EntityBlueprintBuilder components)
	{
		components.Add(new BuildingComponent
		{
			Construction = traitDef.Construction,
			Collision = traitDef.Collision,
		});

		var collisionFootprint = traitDef.Collision;
		var configuredOccupiedLayers = traitDef.OccupiedLayers;
		components.OnSpawn(context =>
		{
			if (!context.Definition.EnableCollision) return;
			if (!context.Entity.TryGet<CollisionComponent>(out var collision) || !collision.EnableCollision) return;
			if (!context.Entity.TryGet<TransformComponent>(out var transform)) return;

			var occupiedLayers = configuredOccupiedLayers ??
			                     (context.Entity.TryGet<SpatialLayerComponent>(out var layer)
				                     ? layer.CollisionLayer
				                     : SpatialLayer.Ground);

			var pathfinding = context.World.Pathfinding;
			pathfinding.Occupancy.Add(
				new EntityHandle(context.Entity),
				collisionFootprint,
				transform.Position,
				collision.Radius,
				pathfinding.Map,
				occupiedLayers);
		});
	}
}
