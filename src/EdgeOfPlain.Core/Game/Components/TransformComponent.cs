using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Components;

public struct TransformComponent
{
	public Vector2d Position;
	public Fixed64 Rotation;

	public Vector2d PreviousPosition;
	public Fixed64 PreviousRotation;
}