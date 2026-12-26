using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct ArcEffectComponent
{
	public int ProjectileId;
	public Vector2d Origin;
	public Fixed64 Rotation;
	public Fixed64 Radius;
	public Fixed64 ArcAngle;
	public Fixed64 RemainingDuration;
}
