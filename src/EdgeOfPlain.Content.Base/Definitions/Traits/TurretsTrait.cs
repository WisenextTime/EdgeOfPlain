using System.Collections.Generic;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Content.Base.Definitions.Traits;

[ContentTypeName("turretsTrait")]
public class TurretsTrait : TraitDef
{
	public List<TurretDef> Turrets { get; set; } = [];
}
