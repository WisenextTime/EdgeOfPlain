using System;
using Arch.Core;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Spatial;

public readonly record struct SpatialUnitEntry(
	Entity Entity,
	UnitId UnitId,
	StableEntityId StableId,
	Vector2d Position,
	Fixed64 Radius,
	int OwnerPlayerId,
	SpatialLayer Layer,
	bool EnableCollision);

public readonly record struct SegmentHit(
	SpatialUnitEntry Entry,
	Fixed64 ImpactT,
	Fixed64 Distance);

public interface ISpatialUnitFilter
{
	bool Matches(in SpatialUnitEntry entry);
}

public readonly struct AnyUnitFilter : ISpatialUnitFilter
{
	public bool Matches(in SpatialUnitEntry entry) => true;
}

public readonly struct PredicateUnitFilter(Func<SpatialUnitEntry, bool> predicate) : ISpatialUnitFilter
{
	private readonly Func<SpatialUnitEntry, bool> _predicate = predicate ?? throw new ArgumentNullException(nameof(predicate));

	public bool Matches(in SpatialUnitEntry entry) => _predicate(entry);
}

public readonly struct SpatialLayerUnitFilter(SpatialLayer targetLayers, UnitId excludeUnit = default) : ISpatialUnitFilter
{
	public bool Matches(in SpatialUnitEntry entry)
		=> (entry.Layer & targetLayers) != SpatialLayer.None &&
		   (!excludeUnit.IsValid || entry.UnitId != excludeUnit);
}
