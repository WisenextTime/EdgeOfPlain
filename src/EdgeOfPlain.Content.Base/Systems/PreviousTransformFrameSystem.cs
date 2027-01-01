using Arch.Core;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Systems;

public class PreviousTransformFrameSystem : IFrameSystem
{
	private static readonly QueryDescription _transformQuery =
		new QueryDescription().WithAll<TransformComponent>();
	private static readonly QueryDescription _layerQuery =
		new QueryDescription().WithAll<SpatialLayerComponent>();

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		var forEach = new CopyPreviousTransform();
		gameWorld.World.InlineQuery<CopyPreviousTransform, TransformComponent>(in _transformQuery, ref forEach);

		var layerForEach = new CopyPreviousAltitude();
		gameWorld.World.InlineQuery<CopyPreviousAltitude, SpatialLayerComponent>(in _layerQuery, ref layerForEach);
	}

	private struct CopyPreviousTransform : IForEach<TransformComponent>
	{
		public void Update(ref TransformComponent transform)
		{
			transform.PreviousPosition = transform.Position;
			transform.PreviousRotation = transform.Rotation;
		}
	}

	private struct CopyPreviousAltitude : IForEach<SpatialLayerComponent>
	{
		public void Update(ref SpatialLayerComponent layer)
		{
			layer.PreviousAltitude = layer.Altitude;
		}
	}
}
