using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Serialization;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Maps;

public sealed class RegionDef
{
	[JsonRequired]
	public string Id { get; set; } = string.Empty;

	[JsonRequired]
	public RegionShapeDef Shape { get; set; } = new PointRegionShapeDef();
}

[PolymorphicType]
public abstract class RegionShapeDef
{
	public abstract bool Contains(Vector2d point);

	public virtual string? Validate(LocalizationStore? localization) => null;
}

[ContentTypeName("point")]
public sealed class PointRegionShapeDef : RegionShapeDef
{
	public Vector2d Position { get; set; }

	public override bool Contains(Vector2d point)
		=> point.X == Position.X && point.Y == Position.Y;
}

[ContentTypeName("rect")]
public sealed class RectRegionShapeDef : RegionShapeDef
{
	public Vector2d Position { get; set; }

	public Vector2d Size { get; set; }

	public override bool Contains(Vector2d point)
		=> point.X >= Position.X && point.X <= Position.X + Size.X &&
		   point.Y >= Position.Y && point.Y <= Position.Y + Size.Y;

	public override string? Validate(LocalizationStore? localization)
		=> Size.X < Fixed64.Zero || Size.Y < Fixed64.Zero
			? (localization ?? LocalizationStore.DefaultFallback).GetMessage("error-trigger-rect-size-negative")
			: null;
}

[ContentTypeName("circle")]
public sealed class CircleRegionShapeDef : RegionShapeDef
{
	public Vector2d Position { get; set; }

	public Fixed64 Radius { get; set; }

	public override bool Contains(Vector2d point)
	{
		var dx = point.X - Position.X;
		var dy = point.Y - Position.Y;
		return dx * dx + dy * dy <= Radius * Radius;
	}

	public override string? Validate(LocalizationStore? localization)
		=> Radius < Fixed64.Zero
			? (localization ?? LocalizationStore.DefaultFallback).GetMessage("error-trigger-circle-radius-negative")
			: null;
}
