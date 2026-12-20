using Arch.Core;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Systems;

public class EntityDeathQueueSystem : IQueueSystem
{
	public void Operation(QueueWorld world)
	{
		var description = new QueryDescription().WithAll<HealthComponent>();
		world.Query(description, (in EntityHandle handle, in HealthComponent health) =>
		{
			if (health.Health > 0) return;
			if (!world.TryGetId(handle, out var id)) return;
			world.Enqueue(new DeleteEntityCommand(id) { PlayerId = OwnerComponent.Unassigned });
		});
	}
}