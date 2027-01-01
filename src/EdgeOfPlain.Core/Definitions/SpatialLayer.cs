using System;

namespace EdgeOfPlain.Core.Definitions;

[Flags]
public enum SpatialLayer : byte
{
	None = 0,
	Ground = 1 << 0,
	Water = 1 << 1,
	Underwater = 1 << 2,
	Air = 1 << 3,
	Surface = Ground | Water,
	Naval = Water | Underwater,
	All = Ground | Water | Underwater | Air,
}

public static class SpatialLayers
{
	public static SpatialLayer DefaultFromPassage(PassageMask passage)
	{
		if (passage == PassageMask.Air) return SpatialLayer.Air;
		if (passage == PassageMask.Water) return SpatialLayer.Water;
		return SpatialLayer.Ground;
	}

	public static SpatialLayer ResolveSurfaceLayer(PassageMask tilePassage, SpatialLayer fallback)
	{
		var hasGround = (tilePassage & PassageMask.Ground) != PassageMask.None;
		var hasWater = (tilePassage & PassageMask.Water) != PassageMask.None;

		if (hasGround && !hasWater) return SpatialLayer.Ground;
		if (hasWater && !hasGround) return SpatialLayer.Water;
		if (hasGround) return SpatialLayer.Ground;
		if (hasWater) return SpatialLayer.Water;
		return fallback;
	}

	public static bool IsSingleLayer(SpatialLayer layer)
		=> layer is SpatialLayer.Ground or SpatialLayer.Water or SpatialLayer.Underwater or SpatialLayer.Air;
}
