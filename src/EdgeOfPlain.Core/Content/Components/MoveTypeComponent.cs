using EdgeOfPlain.Core.Game.Worlds.Maps;

namespace EdgeOfPlain.Core.Content.Components;

public struct MoveTypeComponent(PassageMask type)
{
	public PassageMask Type = type;
}