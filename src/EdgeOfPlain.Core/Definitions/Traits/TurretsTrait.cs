using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Definitions.Turrets;

namespace EdgeOfPlain.Core.Definitions.Traits;

[ContentTypeName("turretsTrait")]
public class TurretsTrait : TraitDef
{
	public List<TurretDef> Turrets { get; set; } = [];
}
