using System;
using EdgeOfPlain.Client.UI.Hud;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Client.Net;

internal sealed class MatchSessionHudView(MatchSession session, MatchLoop loop) : IMatchSessionView
{
	private readonly MatchSession _session = session ?? throw new ArgumentNullException(nameof(session));
	private readonly MatchLoop _loop = loop ?? throw new ArgumentNullException(nameof(loop));

	public GameContent Content => _session.Content;

	public GameCore? Core => _session.Core;

	public GameWorld? World => _loop.World;

	public GameMap? GameMap => _session.GameMap;

	public int? LocalPlayerId => _session.Client.PlayerId;

	public long Tick => _loop.Tick;

	public bool IsHost => _session.IsHost;

	public bool IsAdministrator => _session.IsAdministrator;

	public bool IsStarted => _session.IsStarted;

	public bool IsRunning => _loop.IsRunning;

	public bool IsDisconnected => _loop.IsDisconnected;

	public string? DisconnectReason => _loop.DisconnectReason;

	public void SubmitCommand<TCommand>(in TCommand command) where TCommand : struct, INetworkCommand
		=> _loop.Input.Add(in command);
}
