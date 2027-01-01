using System;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Client.Api.UI.Hud;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Net;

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

	public string? LocalPlayerName
		=> _session.Client.PlayerId is { } id ? _session.Client.Room.Find(id)?.Name : null;

	public int? LocalTeam
	{
		get
		{
			if (_session.Client.PlayerId is not { } id) return null;
			if (_session.Core?.Players.TryGetTeam(id, out var team) == true) return team;
			return _session.Client.Room.Find(id)?.Team;
		}
	}

	public string? LocalFactionId
	{
		get
		{
			if (_session.Client.PlayerId is not { } playerId) return null;
			if (_session.Core?.Players.GetFaction(playerId) is { } coreFaction) return coreFaction;
			return _session.Client.Room.Find(playerId)?.FactionId;
		}
	}

	public PlayerData? LocalPlayer
		=> _session.Client.PlayerId is { } id ? _session.Core?.Players.Get(id) : null;

	public FactionDef? LocalFaction
		=> LocalFactionId is { } fid ? Content.Store.Get<FactionDef>(fid) : null;

	public IReadOnlyList<MatchPlayerInfo> Players
	{
		get
		{
			var roomPlayers = _session.Client.Room.Players;
			var core = _session.Core;

			if (roomPlayers.Count == 0)
			{
				if (core is null) return [];

				var fallback = new List<MatchPlayerInfo>();
				foreach (var (playerId, data) in core.Players.Entries.OrderBy(static pair => pair.Key))
				{
					if (playerId < 0) continue;
					fallback.Add(new MatchPlayerInfo(
						playerId,
						$"Player {playerId}",
						data.Team,
						IsAi: false,
						data.FactionId,
						data));
				}

				return fallback;
			}

			var result = new List<MatchPlayerInfo>(roomPlayers.Count);
			foreach (var roomPlayer in roomPlayers)
			{
				var data = core?.Players.Get(roomPlayer.Id);
				var team = data is { Team: not PlayerData.UnassignedTeam } ? data.Team : roomPlayer.Team;
				var factionId = data?.FactionId ?? roomPlayer.FactionId;
				result.Add(new MatchPlayerInfo(
					roomPlayer.Id,
					roomPlayer.Name,
					team,
					roomPlayer.Kind == RoomPlayerKind.Ai,
					factionId,
					data));
			}

			return result;
		}
	}

	public long Tick => _loop.Tick;

	public bool IsHost => _session.IsHost;

	public bool IsAdministrator => _session.IsAdministrator;

	public bool IsStarted => _session.IsStarted;

	public bool IsRunning => _loop.IsRunning;

	public bool IsDisconnected => _loop.IsDisconnected;

	public string? DisconnectReason => _loop.DisconnectReason;

	public MatchRules Rules => _session.Rules;

	public bool IsSandboxMode => _session.Rules.SandboxMode;

	public bool FogOfWarEnabled
		=> _loop.World is { } world && world.TryGetService<FogOfWarService>(out var fog)
			? fog.Enabled
			: _session.Rules.FogOfWarEnabled;

	public void SubmitCommand<TCommand>(in TCommand command) where TCommand : struct, INetworkCommand
		=> _loop.Input.Add(in command);
}
