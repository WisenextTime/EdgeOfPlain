using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets.Components;

public struct AreaDamageComponent
{
	public int Damage;
	public Fixed64 Radius;
	public Fixed64 EdgeDamageRatio;
	public SpatialLayer TargetLayers;
	public bool FriendlyFire;
	public bool ExcludeDirectTarget;
}
