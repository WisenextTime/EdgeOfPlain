namespace EdgeOfPlain.Core.Game;

public sealed class PlayerData
{
	public const int UnassignedTeam = -1;

	public int Team { get; set; } = UnassignedTeam;

	public PlayerData Clone() => new() { Team = Team };
}
