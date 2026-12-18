using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Components.Turrets;

public struct AreaDamageComponent
{
	public int Damage;
	public Fixed64 Radius;
	public Fixed64 EdgeDamageRatio;
	public bool FriendlyFire;
	public bool ExcludeDirectTarget;
}
