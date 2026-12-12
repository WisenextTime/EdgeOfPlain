using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace EdgeOfPlain.Core.Game;

public sealed class PlayerTable
{
	public const int Unassigned = PlayerData.UnassignedTeam;

	private readonly Dictionary<int, PlayerData> _players = [];

	public int Count => _players.Count;

	public IReadOnlyDictionary<int, PlayerData> Entries => _players;

	public PlayerData GetOrCreate(int playerId)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(playerId);
		if (_players.TryGetValue(playerId, out var data)) return data;

		data = new PlayerData();
		_players.Add(playerId, data);
		return data;
	}

	public bool TryGet(int playerId, [NotNullWhen(true)] out PlayerData? data)
	{
		if (playerId < 0)
		{
			data = null;
			return false;
		}

		return _players.TryGetValue(playerId, out data);
	}

	public PlayerData? Get(int playerId) => playerId < 0 ? null : _players.GetValueOrDefault(playerId);

	public void SetTeam(int playerId, int team)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(team);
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

	public bool Remove(int playerId) => _players.Remove(playerId);

	public void Clear() => _players.Clear();

	internal void Restore(IEnumerable<KeyValuePair<int, PlayerData>> players)
	{
		ArgumentNullException.ThrowIfNull(players);
		_players.Clear();
		foreach (var (playerId, data) in players)
		{
			ArgumentOutOfRangeException.ThrowIfNegative(playerId);
			ArgumentNullException.ThrowIfNull(data);
			_players[playerId] = data.Clone();
		}
	}
}
