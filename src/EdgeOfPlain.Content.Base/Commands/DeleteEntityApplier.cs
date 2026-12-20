using Arch.Core.Extensions;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Commands;

public sealed class DeleteEntityApplier : ICommandApplier<DeleteEntityCommand>
{
	public void Apply(GameWorld world, in DeleteEntityCommand command)
	{
		if (!world.Units.TryResolve(world.World, command.Target, out var entity)) return;
		if (command.PlayerId >= 0 &&
		    (!entity.TryGet<OwnerComponent>(out var owner) || owner.PlayerId != command.PlayerId)) return;

		world.DestroyEntity(entity);
	}
}
