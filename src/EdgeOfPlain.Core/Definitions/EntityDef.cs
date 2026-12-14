using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions.Worlds;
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
	public Fixed64 InitHealth { get; set; } = (Fixed64)1;
	[TomlRequired]
	public string Texture { get; set; } = "";

	public PassageMask MoveType { get; set; } = PassageMask.Ground;

	public List<TraitDef> Traits { get; set; } = [];

	[TomlIgnore]
	public EntityBlueprintBuilder Components { get; } = new();

	public EntityDef AddComponent<T>(T component) where T : unmanaged
	{
		Components.Add(component);
		return this;
	}

	public EntityDef AddComponent<T>(Func<EntityDef, T> factory) where T : unmanaged
	{
		Components.Add(factory);
		return this;
	}

	internal void ResetComponents() => Components.Clear();
}
