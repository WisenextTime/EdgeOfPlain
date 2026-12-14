using EdgeOfPlain.Core.Definitions.Worlds;

namespace EdgeOfPlain.Core.Content.Components;

public struct MoveTypeComponent(PassageMask type)
{
	public PassageMask Type = type;
}