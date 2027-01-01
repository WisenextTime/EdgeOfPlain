using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Commands;

public record struct SetFogOfWarCommand(bool Enabled)
	: INetworkCommand, IWorldScopedCommand, IPlayerCommand
{
	public WorldKey WorldKey { get; set; }

	public int PlayerId { get; set; }

	public void Serialize(CommandWriter writer)
	{
		writer.WriteWorldKey(WorldKey);
		writer.WriteBoolean(Enabled);
	}

	public void Deserialize(CommandReader reader)
	{
		WorldKey = reader.ReadWorldKey();
		Enabled = reader.ReadBoolean();
	}
}

public sealed class SetFogOfWarCommandApplier : ICommandApplier<SetFogOfWarCommand>
{
	public void Apply(GameWorld world, in SetFogOfWarCommand command)
	{
		if (!world.Rules.SandboxMode) return;
		FogOfWarService.GetOrCreate(world).SetEnabled(world, command.Enabled);
	}
}
