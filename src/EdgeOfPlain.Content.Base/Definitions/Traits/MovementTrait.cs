using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Content.Base.Definitions.Traits;

[ContentTypeName("movementTrait")]
public class MovementTrait : TraitDef
{
	[TomlRequired]
	public required Fixed64 MaxVelocity { get; set; }

	public Fixed64 Acceleration { get; set; } = Fixed64.Zero;

	[TomlRequired]
	public required Fixed64 RotationalVelocity { get; set; }

	public bool AlignBeforeTurn { get; set; }
}
