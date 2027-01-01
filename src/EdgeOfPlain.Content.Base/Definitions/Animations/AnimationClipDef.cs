using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Definitions.Animations;

public class AnimationClipDef
{
	[JsonRequired]
	public List<int> Frames { get; set; } = [];

	public Fixed64 FrameDuration
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, Fixed64.Zero);
			field = value;
		}
	} = (Fixed64)0.15;

	public bool Loop { get; set; } = true;
}
