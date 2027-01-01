using Arch.Core;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Vision;

public sealed class FogOfWarLifecycleListener : IEntityLifecycleListener
{
	public void OnEntitySpawned(in EntitySpawnContext context)
	{
		FogOfWarService.GetOrCreate(context.World).RevealEntity(context.World, context.Entity);
	}

	public void OnEntityDestroying(GameWorld world, Entity entity, UnitId unitId)
	{
	}
}
