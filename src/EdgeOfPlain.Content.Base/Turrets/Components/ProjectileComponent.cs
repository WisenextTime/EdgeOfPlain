using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct ProjectileComponent
{
	public UnitId Source;
	public int ProjectileId;
	public ProjectileTarget Target;
	public int DirectDamage;
	public Fixed64 Speed;
	public Fixed64 TurnSpeed;
	public Fixed64 RemainingLifetime;
	public Fixed64 HitRadius;
	public PassageMask TargetMask;
}
