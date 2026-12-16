using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.Core.Utils.Toml;
using FixedMathSharp;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Definitions;

[ContentTypeName("entity")]
public class EntityDef(string id) : ContentDef(id)
{
	public const int DefaultCollisionRadius = 16;

	public bool EnableCollision { get; set; } = true;

	public int Radius
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	} = DefaultCollisionRadius;

	[TomlRequired]
	public int MaxHealth { get; set; }

	[TomlConverter(typeof(Fixed64Converter))]
	public Fixed64 InitHealth
	{
		get;
		set
		{
			if (value > 1 || value < 0) throw new ArgumentOutOfRangeException();
			field = value;
		}
	} = (Fixed64)1;
	[TomlRequired]
	public string Texture { get; set; } = "";

	public PassageMask MoveType { get; set; } = PassageMask.Ground;

	public List<TraitDef> Traits { get; set; } = [];
}
