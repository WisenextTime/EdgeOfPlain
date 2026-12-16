using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Game.Worlds.Maps;

public sealed class RegionDef
{
	[TomlRequired]
	public string Id { get; set; } = string.Empty;

	[TomlRequired]
	public RegionShapeDef Shape { get; set; } = new PointRegionShapeDef();
}

[TomlPolymorphic]
public closed class RegionShapeDef
{
	public abstract bool Contains(Vector2d point);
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
}
