using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Commands;

public sealed class SpawnEntityApplier : ICommandApplier<SpawnEntityCommand>
{
	public void Apply(GameWorld world, in SpawnEntityCommand command)
	{
		var transform = command.Transform;
		world.SpawnEntity(command.Definition, in transform, command.PlayerId);
	}
}
