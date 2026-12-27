using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Client.UI.Hud;

public readonly record struct MatchPlayerInfo(
	int Id,
	string Name,
	int Team,
	bool IsAi,
	string? FactionId,
	PlayerData? Data);
