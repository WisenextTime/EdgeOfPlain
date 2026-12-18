using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Components.Turrets;

public struct BeamEffectComponent
{
	public int ProjectileId;
	public Vector2d Start;
	public Vector2d End;
	public Fixed64 RemainingDuration;
}
