using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Client.UI.Hud;

public interface IMatchSessionView
{
	GameContent Content { get; }

	GameCore? Core { get; }

	GameWorld? World { get; }

	GameMap? GameMap { get; }

	int? LocalPlayerId { get; }

	long Tick { get; }

	bool IsHost { get; }

	bool IsAdministrator { get; }

	bool IsStarted { get; }

	bool IsRunning { get; }

	bool IsDisconnected { get; }

	string? DisconnectReason { get; }

	void SubmitCommand<TCommand>(in TCommand command) where TCommand : struct, INetworkCommand;
}
