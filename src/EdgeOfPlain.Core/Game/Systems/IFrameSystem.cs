using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Systems;

public interface IFrameSystem
{
	void Operation(GameWorld world, Fixed64 delta);
}
