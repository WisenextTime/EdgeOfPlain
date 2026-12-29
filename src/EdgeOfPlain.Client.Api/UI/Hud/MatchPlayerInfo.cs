using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Client.Api.UI.Hud;

public readonly record struct MatchPlayerInfo(
	int Id,
	string Name,
	int Team,
	bool IsAi,
	string? FactionId,
	PlayerData? Data);
