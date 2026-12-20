using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public enum ProjectileTargetKind : byte
{
	None = 0,
	Ground = 1,
	Unit = 2,
}

public struct ProjectileTarget
{
	public ProjectileTargetKind Kind;
	public UnitId Unit;
	public Vector2d Position;

	public readonly bool IsValid => Kind switch
	{
		ProjectileTargetKind.Ground => true,
		ProjectileTargetKind.Unit => Unit.IsValid,
		_ => false,
	};

	public static ProjectileTarget None => default;

	public static ProjectileTarget Ground(Vector2d position) => new()
	{
		Kind = ProjectileTargetKind.Ground,
		Position = position,
	};

	public static ProjectileTarget FromUnit(UnitId unit, Vector2d lastKnownPosition = default) => new()
	{
		Kind = ProjectileTargetKind.Unit,
		Unit = unit,
		Position = lastKnownPosition,
	};
}
