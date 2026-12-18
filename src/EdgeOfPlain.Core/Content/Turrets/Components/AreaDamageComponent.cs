using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Turrets.Components;

public struct AreaDamageComponent
{
	public int Damage;
	public Fixed64 Radius;
	public Fixed64 EdgeDamageRatio;
	public bool FriendlyFire;
	public bool ExcludeDirectTarget;
}
