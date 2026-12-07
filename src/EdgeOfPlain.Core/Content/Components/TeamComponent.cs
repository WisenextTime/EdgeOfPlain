using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Core.Content.Components;

public struct TeamComponent(int team, int playerId = TeamComponent.Unassigned)
{
	public const int Unassigned = -1;

	public int Team = team;
	public int PlayerId = playerId;

	public static TeamComponent CreateComponent(EntityDef _) => new();
}
