using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Components;

public enum CombatOrderKind : byte
{
	None = 0,
	AttackUnit = 1,
}

public struct CombatOrderComponent
{
	public CombatOrderKind Kind;
	public UnitId TargetUnit;
	public int RepathCooldown;
}
