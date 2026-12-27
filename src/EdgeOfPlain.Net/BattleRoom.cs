using System;
using System.Collections.Generic;

namespace EdgeOfPlain.Net;

public enum BattleRoomState { Lobby, Loading, Running, Synchronizing }

public enum RoomPlayerKind : byte { Human = 0, Ai = 1 }

public readonly record struct RoomPlayer(int Id, string Name, int Team, RoomPlayerKind Kind, string? FactionId = null);

public sealed class BattleRoom
{
	private readonly List<RoomPlayer> _players = [];

	public BattleRoom(string modChecksum, BattleRoomOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(modChecksum);
		TurnProtocol.ValidateChecksum(modChecksum);
		Options = options ?? BattleRoomOptions.Default;
		Options.Validate();
		ModChecksum = modChecksum;
		Players = _players.AsReadOnly();
	}

	public string ModChecksum { get; }
	public BattleRoomOptions Options { get; internal set; }
	public IReadOnlyList<RoomPlayer> Players { get; }
	public int Count => _players.Count;

	public BattleRoomState State { get; internal set; }
	public int? AdministratorId { get; internal set; }

	public RoomPlayer? Find(int id)
	{
		foreach (var player in _players)
			if (player.Id == id) return player;
		return null;
	}

	internal void RemovePlayer(int id) => _players.RemoveAll(player => player.Id == id);

	internal void SetPlayers(IEnumerable<RoomPlayer> players)
	{
		_players.Clear();
		_players.AddRange(players);
	}

	internal void Reset()
	{
		_players.Clear();
		State = BattleRoomState.Lobby;
		AdministratorId = null;
	}
}