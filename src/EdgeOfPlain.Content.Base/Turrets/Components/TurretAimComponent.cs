using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct TurretAimComponent
{
	public ProjectileTarget Target;
	public Fixed64 Range;
	public Fixed64 TurnSpeed;
	public bool LockToHost;
}
