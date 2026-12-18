using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Turrets.Components;

public struct TurretMountComponent
{
	public UnitId Parent;
	public int SlotIndex;
	public Vector2d Offset;
	public Fixed64 LocalRotation;
}
