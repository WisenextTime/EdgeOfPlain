using System;

namespace EdgeOfPlain.Core.Game.Maps;

/// <summary>The kind of map-local value a string property refers to.</summary>
public enum MapReferenceKind
{
	Region,
	PointRegion,
	Trigger,
	Entity,
	Variable,
}

/// <summary>
/// Marks a string property as a reference to content or another entry in the same map. The map
/// editor uses this to offer a picker instead of a free-text field and to keep the reference in
/// sync when the referenced entry is renamed.
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class MapReferenceAttribute(MapReferenceKind kind) : Attribute
{
	public MapReferenceKind Kind { get; } = kind;
}
