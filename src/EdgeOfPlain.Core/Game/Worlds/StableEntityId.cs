using System;

namespace EdgeOfPlain.Core.Game.Worlds;

public readonly record struct StableEntityId(byte Kind, long Value) : IComparable<StableEntityId>
{
	public static StableEntityId None => default;

	public static StableEntityId FromUnit(UnitId id) => new(1, id.Value);

	public static StableEntityId FromSimulation(long id) => new(2, id);

	public bool IsValid => Kind != 0 && Value > 0;

	public int CompareTo(StableEntityId other)
	{
		var kind = Kind.CompareTo(other.Kind);
		return kind != 0 ? kind : Value.CompareTo(other.Value);
	}
}
