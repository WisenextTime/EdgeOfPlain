using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Commands;

public sealed class SpawnEntityApplier : ICommandApplier<SpawnEntityCommand>
{
	public void Apply(GameWorld world, in SpawnEntityCommand command)
	{
		var ownerId = command.OwnerPlayerId ?? command.PlayerId;
		if (command.Team is { } team)
			world.Players.SetTeam(ownerId, team);

		var transform = command.Transform;
		world.SpawnEntity(command.Definition, in transform, ownerId);
	}
}
