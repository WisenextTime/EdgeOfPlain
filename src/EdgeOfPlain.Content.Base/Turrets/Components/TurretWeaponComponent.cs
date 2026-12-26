using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct TurretWeaponComponent
{
	public int ProjectileId;
	public Vector2d MuzzleOffset;
	public Fixed64 WarmupTime;
	public Fixed64 WarmupRemaining;
	public Fixed64 DelayTime;
	public Fixed64 DelayRemaining;
	public bool CanFireWhileMoving;
}
