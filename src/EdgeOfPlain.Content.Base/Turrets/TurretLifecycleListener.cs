using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class TurretLifecycleListener : IEntityLifecycleListener
{
	public void OnEntitySpawned(in EntitySpawnContext context)
	{
	}

	public void OnEntityDestroying(GameWorld world, Entity entity, UnitId unitId)
	{
		if (entity.TryGet<TurretHostComponent>(out var host) && host.Count > 0)
		{
			TurretHierarchy.GetOrCreate(world).DestroyChildren(world, entity);
		}
		else if (entity.Has<TurretMountComponent>() && TurretHierarchy.TryGet(world) is { } hierarchy)
		{
			if (hierarchy.TryGetParent(world, entity, out var parent) &&
			    parent.TryGet<TurretHostComponent>(out var parentHost) &&
			    parentHost.Count > 0)
			{
				parentHost.Count--;
				parent.Set(parentHost);
			}

			hierarchy.Detach(entity);
		}
	}
}
