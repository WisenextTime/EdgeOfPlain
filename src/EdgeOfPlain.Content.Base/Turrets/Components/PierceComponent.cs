using System.Runtime.CompilerServices;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct HitHistoryEntry
{
	public UnitId Unit;
	public Fixed64 LockoutRemaining;
}

[InlineArray(Capacity)]
public struct HitHistoryBuffer
{
	public const int Capacity = 8;
	private HitHistoryEntry _element0;
}

public struct PierceComponent
{
	public const int UnlimitedHits = -1;

	public int RemainingHits;
	public Fixed64 DamageFalloff;
	public PierceFalloffMode FalloffMode;
	public Fixed64 RehitCooldown;
	public Fixed64 PostHitStraightTime;
	public HitHistoryBuffer HitHistory;
	public int HitCount;

	public readonly bool IsUnlimited => RemainingHits == UnlimitedHits;

	public readonly bool HasHit(UnitId unit)
	{
		if (!unit.IsValid) return false;

		var count = HitCount < HitHistoryBuffer.Capacity ? HitCount : HitHistoryBuffer.Capacity;
		for (var i = 0; i < count; i++)
		{
			var entry = HitHistory[i];
			if (entry.Unit == unit && entry.LockoutRemaining != Fixed64.Zero)
				return true;
		}

		return false;
	}

	public void RecordHit(UnitId unit)
	{
		if (!unit.IsValid) return;

		HitHistory[HitCount % HitHistoryBuffer.Capacity] = new HitHistoryEntry
		{
			Unit = unit,
			LockoutRemaining = RehitCooldown > Fixed64.Zero ? RehitCooldown : (Fixed64)(-1),
		};
		HitCount++;

		if (RemainingHits > 0) RemainingHits--;
	}

	public void TickLockouts(Fixed64 delta)
	{
		if (delta <= Fixed64.Zero) return;

		var count = HitCount < HitHistoryBuffer.Capacity ? HitCount : HitHistoryBuffer.Capacity;
		for (var i = 0; i < count; i++)
		{
			var remaining = HitHistory[i].LockoutRemaining;
			if (remaining <= Fixed64.Zero) continue;

			remaining -= delta;
			HitHistory[i].LockoutRemaining = remaining > Fixed64.Zero ? remaining : Fixed64.Zero;
		}
	}
}
