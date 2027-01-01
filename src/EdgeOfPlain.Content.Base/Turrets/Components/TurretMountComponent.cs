using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct TurretMountComponent
{
	public UnitId Parent;
	public int SlotIndex;
	public Vector2d Offset;
	public Fixed64 LocalRotation;
	public int VisualId;
}
