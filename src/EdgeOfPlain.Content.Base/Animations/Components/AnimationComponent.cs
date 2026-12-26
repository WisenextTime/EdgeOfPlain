using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Animations.Components;

public enum AnimationState : byte
{
	Idle = 0,
	Move = 1,
	Attack = 2,
}

public struct AnimationComponent
{
	public int AnimationSetId;
	public AnimationState State;
	public Fixed64 StateTime;
	public Fixed64 AttackRemaining;
}
