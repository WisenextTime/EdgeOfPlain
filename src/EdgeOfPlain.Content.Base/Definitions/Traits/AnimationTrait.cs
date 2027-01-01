using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using EdgeOfPlain.Content.Base.Definitions.Animations;
using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Content.Base.Definitions.Traits;

[ContentTypeName("animationTrait")]
public class AnimationTrait : TraitDef
{
	[JsonRequired]
	public int FrameWidth
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			field = value;
		}
	}

	[JsonRequired]
	public int FrameHeight
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			field = value;
		}
	}

	public int Columns
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	}

	public int SpacingX
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	}

	public int SpacingY
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	}

	public Dictionary<string, AnimationClipDef> Clips { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
