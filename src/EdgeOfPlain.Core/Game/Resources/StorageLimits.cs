using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Resources;

internal static class StorageLimits
{
	public static Fixed64 Offset(Fixed64 current, Fixed64 delta)
	{
		if (current < Fixed64.Zero) return current;

		var value = current + delta;
		return value < Fixed64.Zero ? Fixed64.Zero : value;
	}
}
