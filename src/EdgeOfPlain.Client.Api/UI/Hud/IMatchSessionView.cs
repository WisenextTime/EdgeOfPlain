using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Client.Api.UI.Hud;

public interface IMatchSessionView
{
	GameContent Content { get; }

	GameCore? Core { get; }

	GameWorld? World { get; }

	GameMap? GameMap { get; }

	int? LocalPlayerId { get; }

	string? LocalPlayerName { get; }

	int? LocalTeam { get; }

	string? LocalFactionId { get; }

	PlayerData? LocalPlayer { get; }

	FactionDef? LocalFaction { get; }

	IReadOnlyList<MatchPlayerInfo> Players { get; }

	long Tick { get; }

	bool IsHost { get; }

	bool IsAdministrator { get; }

	bool IsStarted { get; }

	bool IsRunning { get; }

	bool IsDisconnected { get; }

	string? DisconnectReason { get; }

	MatchRules Rules => MatchRules.Default;

	bool IsSandboxMode => Rules.SandboxMode;

	bool FogOfWarEnabled => Rules.FogOfWarEnabled;

	void SubmitCommand<TCommand>(in TCommand command) where TCommand : struct, INetworkCommand;
}
