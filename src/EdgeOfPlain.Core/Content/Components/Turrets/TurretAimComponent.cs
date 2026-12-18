using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Components.Turrets;

public struct TurretAimComponent
{
	public ProjectileTarget Target;
	public Fixed64 Range;
	public Fixed64 TurnSpeed;
}
