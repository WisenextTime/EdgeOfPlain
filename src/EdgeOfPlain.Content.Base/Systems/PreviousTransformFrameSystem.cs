using Arch.Core;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Systems;

public class PreviousTransformFrameSystem : IFrameSystem
{
	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		var description = new QueryDescription().WithAll<TransformComponent>();
		gameWorld.World.Query(description, (ref TransformComponent transform) =>
		{
			transform.PreviousPosition = transform.Position;
			transform.PreviousRotation = transform.Rotation;
		});
	}
}
