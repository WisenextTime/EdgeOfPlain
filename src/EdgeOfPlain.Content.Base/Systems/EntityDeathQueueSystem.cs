using Arch.Core;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Systems;

public class EntityDeathQueueSystem : IQueueSystem
{
	private static readonly QueryDescription _healthQuery =
		new QueryDescription().WithAll<HealthComponent>();

	public void Operation(QueueWorld world)
	{
		var forEach = new EnqueueDeadUnits(world);
		world.Query<EnqueueDeadUnits, HealthComponent>(in _healthQuery, ref forEach);
	}

	private struct EnqueueDeadUnits(QueueWorld world) : IForEachWithEntity<HealthComponent>
	{
		public void Update(Entity entity, ref HealthComponent health)
		{
			if (health.Health > 0) return;
			if (!world.TryGetId(new EntityHandle(entity), out var id)) return;
			world.Enqueue(new DeleteEntityCommand(id) { PlayerId = OwnerComponent.Unassigned });
		}
	}
}