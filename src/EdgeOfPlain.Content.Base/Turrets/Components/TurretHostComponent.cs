using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct TurretHostComponent
{
	public int Count;
	public Vector2d LastSyncedPosition;
	public Fixed64 LastSyncedRotation;
}
