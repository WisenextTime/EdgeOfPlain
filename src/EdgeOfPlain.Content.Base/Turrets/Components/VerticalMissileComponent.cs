using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct VerticalMissileComponent
{
	public Fixed64 LaunchSpeed;
	public Fixed64 CruiseSpeed;
	public Fixed64 AscentDuration;
	public Fixed64 AscentRemaining;
	public Fixed64 DiveDistance;
	public Fixed64 Altitude;
	public Fixed64 PreviousAltitude;
}
