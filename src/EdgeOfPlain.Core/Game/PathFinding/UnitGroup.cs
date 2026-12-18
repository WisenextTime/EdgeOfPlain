using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Pathfinding;

public sealed class UnitGroup(params UnitId[] units)
{
	public List<UnitId> Units { get; } = [.. units];

	public int Count => Units.Count;

	public static UnitGroup Empty => new();
}