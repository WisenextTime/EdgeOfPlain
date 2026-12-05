namespace EdgeOfPlain.Core.Game.Commands;

public interface IPlayerCommand : ICommand
{
	int PlayerId { get; set; }
}
