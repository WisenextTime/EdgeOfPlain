using System.Runtime.CompilerServices;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Turrets.Components;

[InlineArray(Capacity)]
public struct HitHistoryBuffer
{
	public const int Capacity = 8;
	private UnitId _element0;
}

public struct PierceComponent
{
	public const int UnlimitedHits = -1;

	public int RemainingHits;
	public Fixed64 DamageFalloff;
	public HitHistoryBuffer HitHistory;
	public int HitCount;

	public readonly bool IsUnlimited => RemainingHits == UnlimitedHits;

	public readonly bool HasHit(UnitId unit)
	{
		if (!unit.IsValid) return false;

		var count = HitCount < HitHistoryBuffer.Capacity ? HitCount : HitHistoryBuffer.Capacity;
		for (var i = 0; i < count; i++)
			if (HitHistory[i] == unit)
				return true;

		return false;
	}

	public void RecordHit(UnitId unit)
	{
		if (!unit.IsValid) return;

		HitHistory[HitCount % HitHistoryBuffer.Capacity] = unit;
		HitCount++;

		if (RemainingHits > 0) RemainingHits--;
	}
}
