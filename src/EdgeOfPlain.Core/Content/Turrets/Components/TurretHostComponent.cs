using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Turrets.Components;

public struct TurretHostComponent
{
	public int Count;
	public Vector2d LastSyncedPosition;
	public Fixed64 LastSyncedRotation;
}
