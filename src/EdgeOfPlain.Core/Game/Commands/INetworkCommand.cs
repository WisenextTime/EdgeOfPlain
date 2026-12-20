namespace EdgeOfPlain.Core.Game.Commands;

public interface INetworkCommand : ICommand
{
	void Serialize(CommandWriter writer);

	void Deserialize(CommandReader reader);
}
