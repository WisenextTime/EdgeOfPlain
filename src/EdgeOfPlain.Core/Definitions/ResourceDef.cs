using System;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Definitions;

[ContentTypeName("resource")]
public class ResourceDef(string id) : ContentDef(id)
{
	public bool IsGlobal { get; set; }
	public bool CanBeNegative { get; set; }
	public Fixed64 UnitHoldLimit
	{
		get;
		set
		{
			if (value < Fixed64.Zero)
				throw new ArgumentOutOfRangeException(nameof(value), value, "Unit hold limit must be non-negative.");
			field = value;
		}
	} = (Fixed64)0;
}
