using Arch.Core;
using EdgeOfPlain.Core.Game.Blueprints;

namespace EdgeOfPlain.Core.Game.Worlds;

public interface IEntityLifecycleListener
{
	void OnEntitySpawned(in EntitySpawnContext context);

	void OnEntityDestroying(GameWorld world, Entity entity, UnitId unitId);
}
