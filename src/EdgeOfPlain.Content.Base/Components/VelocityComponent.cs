using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Components;

public struct VelocityComponent
{
	public Fixed64 MaxVelocity;
	public Fixed64 Acceleration;
	public Fixed64 Velocity;

	public Fixed64 RotationalVelocity;

	public bool AlignBeforeTurn;
}