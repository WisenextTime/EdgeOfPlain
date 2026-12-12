using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Core.Content.Components;

public struct OwnerComponent(int playerId = OwnerComponent.Unassigned)
{
	public const int Unassigned = -1;
	public int PlayerId = playerId;

	public static OwnerComponent CreateComponent(EntityDef _) => new();
}
