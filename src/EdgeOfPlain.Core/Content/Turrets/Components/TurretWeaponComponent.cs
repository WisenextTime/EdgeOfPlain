using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Turrets.Components;

public struct TurretWeaponComponent
{
	public int ProjectileId;
	public Fixed64 WarmupTime;
	public Fixed64 WarmupRemaining;
	public Fixed64 DelayTime;
	public Fixed64 DelayRemaining;
}
