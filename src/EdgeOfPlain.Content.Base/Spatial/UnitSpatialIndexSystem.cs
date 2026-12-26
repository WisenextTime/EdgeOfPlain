using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Spatial;

public sealed class UnitSpatialIndexSystem : IFrameSystem
{
	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		UnitSpatialIndex.GetOrCreate(gameWorld).Rebuild(gameWorld);
	}
}
