using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace EdgeOfPlain.Core.Game.Worlds;

public sealed class PlayerTable
{
	public PlayerTable()
	{
		//Neutral
		GetOrCreate(-1);
		SetTeam(-1, Neutral);
	}
	public const int Unassigned = PlayerData.UnassignedTeam;
	public const int Neutral = PlayerData.NeutralTeam;

	private readonly Dictionary<int, PlayerData> _players = [];

	public int Count => _players.Count;

	public IReadOnlyDictionary<int, PlayerData> Entries => _players;

	public PlayerData GetOrCreate(int playerId)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(playerId, -1);
		if (_players.TryGetValue(playerId, out var data)) return data;

		data = new PlayerData();
		_players.Add(playerId, data);
		return data;
	}

	public bool TryGet(int playerId, [NotNullWhen(true)] out PlayerData? data) => _players.TryGetValue(playerId, out data);

	public PlayerData? Get(int playerId) => _players.GetValueOrDefault(playerId);

	public void SetTeam(int playerId, int team)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(team, PlayerData.UnassignedTeam);
		GetOrCreate(playerId).Team = team;
	}

	public bool TryGetTeam(int playerId, out int team)
	{
		if (TryGet(playerId, out var data) && data.Team != PlayerData.UnassignedTeam)
		{
			team = data.Team;
			return true;
		}

		team = PlayerData.UnassignedTeam;
		return false;
	}

	public int GetTeam(int playerId) => Get(playerId)?.Team ?? PlayerData.UnassignedTeam;

	public void SetFaction(int playerId, string? factionId) => GetOrCreate(playerId).FactionId = factionId;

	public string? GetFaction(int playerId) => Get(playerId)?.FactionId;

	public bool AreAllies(int playerA, int playerB)
	{
		if (playerA == playerB) return true;
		var teamA = GetTeam(playerA);
		return teamA >= 0 && teamA == GetTeam(playerB);
	}

	public bool AreHostile(int playerA, int playerB)
	{
		if (playerA == playerB) return false;
		var teamA = GetTeam(playerA);
		var teamB = GetTeam(playerB);
		if (teamA == Neutral || teamB == Neutral) return false;
		if (teamA >= 0 && teamB >= 0) return teamA != teamB;
		return true;
	}

	public bool Remove(int playerId) => _players.Remove(playerId);

	public void Clear() => _players.Clear();

	internal void Restore(IEnumerable<KeyValuePair<int, PlayerData>> players)
	{
		ArgumentNullException.ThrowIfNull(players);
		_players.Clear();
		foreach (var (playerId, data) in players)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(playerId, -1); // -1 is the neutral player.
			ArgumentNullException.ThrowIfNull(data);
			_players[playerId] = data.Clone();
		}
	}
}
