using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Core.Game.Components;

public struct NavigationMaskComponent(PassageMask activePassage, bool canMove = true)
{
	public PassageMask ActivePassage = activePassage;
	public bool CanMove = canMove;
}
