using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct BeamEffectComponent
{
	public int ProjectileId;
	public Vector2d Start;
	public Vector2d End;
	public Fixed64 RemainingDuration;
}
