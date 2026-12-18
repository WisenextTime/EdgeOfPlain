using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Core.Game.Components;

public struct MoveTypeComponent(PassageMask type)
{
	public PassageMask Type = type;
}