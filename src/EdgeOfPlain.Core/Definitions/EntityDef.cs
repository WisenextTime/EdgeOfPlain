using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using FixedMathSharp;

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

	[JsonRequired]
	public int MaxHealth { get; set; }

	public Fixed64 InitHealth
	{
		get;
		set
		{
			if (value > 1 || value < 0) throw new ArgumentOutOfRangeException(nameof(InitHealth));
			field = value;
		}
	} = (Fixed64)1;
	[JsonRequired]
	public string Texture { get; set; } = "";

	/// <summary>
	/// Terrain mask used strictly for build/placement validation, not runtime movement or combat targeting.
	/// </summary>
	public PassageMask PlacementMask { get; set; } = PassageMask.Ground;

	/// <summary>
	/// Optional initial spatial layer for static entities and buildings.
	/// </summary>
	public SpatialLayer? DefaultLayer { get; set; }

	public List<TraitDef> Traits { get; set; } = [];

	public SpatialLayer ResolveInitialLayer()
		=> DefaultLayer ?? SpatialLayers.DefaultFromPassage(PlacementMask);
}
