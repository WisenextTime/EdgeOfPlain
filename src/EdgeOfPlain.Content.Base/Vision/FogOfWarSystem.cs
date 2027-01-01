using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Vision;

public sealed class FogOfWarSystem : IFrameSystem
{
	public void Operation(GameWorld world, Fixed64 delta)
	{
		var fog = FogOfWarService.GetOrCreate(world);
		if (fog.Enabled)
			fog.Refresh(world);
	}
}
