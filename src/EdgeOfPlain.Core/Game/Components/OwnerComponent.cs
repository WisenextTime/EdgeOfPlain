namespace EdgeOfPlain.Core.Game.Components;

public struct OwnerComponent(int playerId = OwnerComponent.Unassigned)
{
	public const int Unassigned = -1;
	public int PlayerId = playerId;
}
