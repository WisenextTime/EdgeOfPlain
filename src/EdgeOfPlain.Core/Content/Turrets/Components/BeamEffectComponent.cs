using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Turrets.Components;

public struct BeamEffectComponent
{
	public int ProjectileId;
	public Vector2d Start;
	public Vector2d End;
	public Fixed64 RemainingDuration;
}
