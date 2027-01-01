using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Components;

public struct SpatialLayerComponent
{
	public SpatialLayer CurrentLayer;
	public SpatialLayer CollisionLayer;
	public Fixed64 Altitude;
	public Fixed64 PreviousAltitude;

	public static SpatialLayerComponent CreateDefault(SpatialLayer layer)
	{
		var altitude = layer switch
		{
			SpatialLayer.Air => Fixed64.One,
			SpatialLayer.Underwater => -Fixed64.One,
			_ => Fixed64.Zero,
		};
		return new SpatialLayerComponent
		{
			CurrentLayer = layer,
			CollisionLayer = layer,
			Altitude = altitude,
			PreviousAltitude = altitude,
		};
	}
}
