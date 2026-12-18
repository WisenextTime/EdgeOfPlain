using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Components.Turrets;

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
