using System;
using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Definitions.Traits;

[ContentTypeName("visionTrait")]
public class VisionTrait : TraitDef
{
	public Fixed64 Range
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	} = (Fixed64)256;
}
