using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Spatial;

public sealed class UnitSpatialIndex
{
	public const int DefaultCellSize = 128;

	private static readonly QueryDescription _unitQuery =
		new QueryDescription().WithAll<TransformComponent, HealthComponent, OwnerComponent>();

	private static readonly Int128 _clipSafeThreshold = (Int128)1 << 60;
	private static readonly Int128 _ratioShiftThreshold = (Int128)1 << 94;

	private readonly long _cellSizeRaw;
	private readonly List<SpatialUnitEntry> _entries = [];
	private readonly List<int> _largeEntries = [];
	private int[] _cellHeads = [];
	private int[] _nextEntry = [];
	private bool _initialized;

	public UnitSpatialIndex(int cellSize = DefaultCellSize)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellSize);
		CellSize = cellSize;
		_cellSizeRaw = ((Fixed64)cellSize).m_rawValue;
	}

	public int CellSize { get; }

	public int GridWidth { get; private set; }

	public int GridHeight { get; private set; }

	public int Count => _entries.Count;

	public int LargeCount => _largeEntries.Count;

	public Fixed64 MaxRegularRadius { get; private set; }

	public int Version { get; private set; }

	public static UnitSpatialIndex GetOrCreate(GameWorld gameWorld, int cellSize = DefaultCellSize)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);

		if (!gameWorld.TryGetService<UnitSpatialIndex>(out var index))
		{
			index = new UnitSpatialIndex(cellSize);
			gameWorld.RegisterService(index);
		}
		index.EnsureInitialized(gameWorld);
		return index;
	}

	public static UnitSpatialIndex? TryGet(GameWorld gameWorld)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);

		if (!gameWorld.TryGetService<UnitSpatialIndex>(out var index)) return null;
		index.EnsureInitialized(gameWorld);
		return index;
	}

	public void Rebuild(GameWorld gameWorld)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);

		_entries.Clear();
		_largeEntries.Clear();
		MaxRegularRadius = Fixed64.Zero;

		var worldWidth = Math.Max(1, gameWorld.Map.Width) * GameMap.TileSize;
		var worldHeight = Math.Max(1, gameWorld.Map.Height) * GameMap.TileSize;
		GridWidth = Math.Max(1, (worldWidth + CellSize - 1) / CellSize);
		GridHeight = Math.Max(1, (worldHeight + CellSize - 1) / CellSize);

		var cellCount = checked(GridWidth * GridHeight);
		if (_cellHeads.Length < cellCount)
			_cellHeads = new int[cellCount];
		Array.Fill(_cellHeads, -1, 0, cellCount);

		var world = gameWorld.World;
		var forEach = new CollectUnitsForEach(gameWorld, _entries);
		world.InlineEntityQuery<CollectUnitsForEach, TransformComponent, HealthComponent, OwnerComponent>(
			in _unitQuery, ref forEach);

		_entries.Sort(CompareEntries);

		var entryCount = _entries.Count;
		if (_nextEntry.Length < entryCount)
			_nextEntry = new int[entryCount];

		var entries = CollectionsMarshal.AsSpan(_entries);
		for (var i = 0; i < entryCount; i++)
		{
			if (entries[i].Radius.m_rawValue > _cellSizeRaw)
				_largeEntries.Add(i);
		}

		// Insert regular entries in reverse sorted order so each cell's linked list
		// iterates in ascending StableId order.
		for (var i = entryCount - 1; i >= 0; i--)
		{
			ref readonly var entry = ref entries[i];
			if (entry.Radius.m_rawValue > _cellSizeRaw) continue;

			if (entry.Radius > MaxRegularRadius)
				MaxRegularRadius = entry.Radius;

			var cellIndex = ClampCellYRaw(entry.Position.Y.m_rawValue) * GridWidth +
			                ClampCellXRaw(entry.Position.X.m_rawValue);
			_nextEntry[i] = _cellHeads[cellIndex];
			_cellHeads[cellIndex] = i;
		}

		_initialized = true;
		Version++;
	}

	public int QueryCircle(
		Vector2d center,
		Fixed64 radius,
		List<SpatialUnitEntry> results,
		bool includeTargetRadius = true)
		=> QueryCircle(center, radius, default(AnyUnitFilter), results, includeTargetRadius);

	public int QueryCircle(
		Vector2d center,
		Fixed64 radius,
		Func<SpatialUnitEntry, bool> predicate,
		List<SpatialUnitEntry> results,
		bool includeTargetRadius = true)
	{
		ArgumentNullException.ThrowIfNull(predicate);
		return QueryCircle(center, radius, new PredicateUnitFilter(predicate), results, includeTargetRadius);
	}

	public int QueryCircle<TFilter>(
		Vector2d center,
		Fixed64 radius,
		in TFilter filter,
		List<SpatialUnitEntry> results,
		bool includeTargetRadius = true)
		where TFilter : struct, ISpatialUnitFilter
	{
		if (radius < Fixed64.Zero)
			throw new ArgumentOutOfRangeException(nameof(radius), radius, "Query radius must be non-negative.");
		ArgumentNullException.ThrowIfNull(results);

		results.Clear();
		if (!_initialized || _entries.Count == 0) return 0;

		var localFilter = filter;
		var entries = CollectionsMarshal.AsSpan(_entries);
		var expandRaw = (Int128)radius.m_rawValue + (includeTargetRadius ? MaxRegularRadius.m_rawValue : 0);

		var minCx = ClampCellXRaw(center.X.m_rawValue - expandRaw);
		var maxCx = ClampCellXRaw(center.X.m_rawValue + expandRaw);
		var minCy = ClampCellYRaw(center.Y.m_rawValue - expandRaw);
		var maxCy = ClampCellYRaw(center.Y.m_rawValue + expandRaw);

		for (var cy = minCy; cy <= maxCy; cy++)
		{
			var rowOffset = cy * GridWidth;
			for (var cx = minCx; cx <= maxCx; cx++)
			{
				for (var i = _cellHeads[rowOffset + cx]; i >= 0; i = _nextEntry[i])
					TestCircleEntry(in entries[i], center, radius.m_rawValue, includeTargetRadius, ref localFilter, results);
			}
		}

		for (var i = 0; i < _largeEntries.Count; i++)
			TestCircleEntry(in entries[_largeEntries[i]], center, radius.m_rawValue, includeTargetRadius, ref localFilter, results);

		results.Sort(CompareEntries);
		return results.Count;
	}

	public bool TryFindNearest(
		Vector2d center,
		Fixed64 maxRange,
		out SpatialUnitEntry nearest,
		bool includeTargetRadius = true)
		=> TryFindNearest(center, maxRange, default(AnyUnitFilter), out nearest, includeTargetRadius);

	public bool TryFindNearest(
		Vector2d center,
		Fixed64 maxRange,
		Func<SpatialUnitEntry, bool> predicate,
		out SpatialUnitEntry nearest,
		bool includeTargetRadius = true)
	{
		ArgumentNullException.ThrowIfNull(predicate);
		return TryFindNearest(center, maxRange, new PredicateUnitFilter(predicate), out nearest, includeTargetRadius);
	}

	public bool TryFindNearest<TFilter>(
		Vector2d center,
		Fixed64 maxRange,
		in TFilter filter,
		out SpatialUnitEntry nearest,
		bool includeTargetRadius = true)
		where TFilter : struct, ISpatialUnitFilter
	{
		if (maxRange < Fixed64.Zero)
			throw new ArgumentOutOfRangeException(nameof(maxRange), maxRange, "Max range must be non-negative.");

		nearest = default;
		if (!_initialized || _entries.Count == 0) return false;

		var localFilter = filter;
		var entries = CollectionsMarshal.AsSpan(_entries);
		var found = false;
		UInt128 bestDistSq = default;

		for (var i = 0; i < _largeEntries.Count; i++)
			ConsiderNearestEntry(in entries[_largeEntries[i]], center, maxRange.m_rawValue, includeTargetRadius, ref localFilter, ref found, ref bestDistSq, ref nearest);

		var expandRaw = (Int128)maxRange.m_rawValue + (includeTargetRadius ? MaxRegularRadius.m_rawValue : 0);
		var minCx = ClampCellXRaw(center.X.m_rawValue - expandRaw);
		var maxCx = ClampCellXRaw(center.X.m_rawValue + expandRaw);
		var minCy = ClampCellYRaw(center.Y.m_rawValue - expandRaw);
		var maxCy = ClampCellYRaw(center.Y.m_rawValue + expandRaw);

		var originCx = ClampCellXRaw(center.X.m_rawValue);
		var originCy = ClampCellYRaw(center.Y.m_rawValue);

		var maxRing = Math.Max(
			Math.Max(Math.Abs(originCx - minCx), Math.Abs(maxCx - originCx)),
			Math.Max(Math.Abs(originCy - minCy), Math.Abs(maxCy - originCy)));

		for (var ring = 0; ring <= maxRing; ring++)
		{
			if (found && ring >= 2)
			{
				var minRingDistRaw = (Int128)(ring - 1) * _cellSizeRaw;
				if (bestDistSq < SquareAbs(minRingDistRaw))
					break;
			}

			if (ring == 0)
			{
				if (originCx >= minCx && originCx <= maxCx && originCy >= minCy && originCy <= maxCy)
					VisitCellNearest(originCx, originCy, entries, center, maxRange.m_rawValue, includeTargetRadius, ref localFilter, ref found, ref bestDistSq, ref nearest);
				continue;
			}

			var topY = originCy - ring;
			var bottomY = originCy + ring;
			var leftX = originCx - ring;
			var rightX = originCx + ring;

			var spanMinX = Math.Max(minCx, leftX);
			var spanMaxX = Math.Min(maxCx, rightX);
			var spanMinY = Math.Max(minCy, topY + 1);
			var spanMaxY = Math.Min(maxCy, bottomY - 1);

			if (topY >= minCy && topY <= maxCy)
			{
				for (var cx = spanMinX; cx <= spanMaxX; cx++)
					VisitCellNearest(cx, topY, entries, center, maxRange.m_rawValue, includeTargetRadius, ref localFilter, ref found, ref bestDistSq, ref nearest);
			}

			if (bottomY >= minCy && bottomY <= maxCy)
			{
				for (var cx = spanMinX; cx <= spanMaxX; cx++)
					VisitCellNearest(cx, bottomY, entries, center, maxRange.m_rawValue, includeTargetRadius, ref localFilter, ref found, ref bestDistSq, ref nearest);
			}

			if (leftX >= minCx && leftX <= maxCx)
			{
				for (var cy = spanMinY; cy <= spanMaxY; cy++)
					VisitCellNearest(leftX, cy, entries, center, maxRange.m_rawValue, includeTargetRadius, ref localFilter, ref found, ref bestDistSq, ref nearest);
			}

			if (rightX >= minCx && rightX <= maxCx)
			{
				for (var cy = spanMinY; cy <= spanMaxY; cy++)
					VisitCellNearest(rightX, cy, entries, center, maxRange.m_rawValue, includeTargetRadius, ref localFilter, ref found, ref bestDistSq, ref nearest);
			}
		}

		return found;
	}

	public int QuerySegment(
		Vector2d start,
		Vector2d end,
		Fixed64 halfWidth,
		List<SegmentHit> results,
		bool includeTargetRadius = true)
		=> QuerySegment(start, end, halfWidth, default(AnyUnitFilter), results, includeTargetRadius);

	public int QuerySegment(
		Vector2d start,
		Vector2d end,
		Fixed64 halfWidth,
		Func<SpatialUnitEntry, bool> predicate,
		List<SegmentHit> results,
		bool includeTargetRadius = true)
	{
		ArgumentNullException.ThrowIfNull(predicate);
		return QuerySegment(start, end, halfWidth, new PredicateUnitFilter(predicate), results, includeTargetRadius);
	}

	public int QuerySegment<TFilter>(
		Vector2d start,
		Vector2d end,
		Fixed64 halfWidth,
		in TFilter filter,
		List<SegmentHit> results,
		bool includeTargetRadius = true)
		where TFilter : struct, ISpatialUnitFilter
	{
		if (halfWidth < Fixed64.Zero)
			throw new ArgumentOutOfRangeException(nameof(halfWidth), halfWidth, "Half width must be non-negative.");
		ArgumentNullException.ThrowIfNull(results);

		results.Clear();
		if (!_initialized || _entries.Count == 0) return 0;

		var localFilter = filter;
		var entries = CollectionsMarshal.AsSpan(_entries);
		var expandRaw = (Int128)halfWidth.m_rawValue + (includeTargetRadius ? MaxRegularRadius.m_rawValue : 0);

		var startX = (Int128)start.X.m_rawValue;
		var startY = (Int128)start.Y.m_rawValue;
		var endX = (Int128)end.X.m_rawValue;
		var endY = (Int128)end.Y.m_rawValue;

		var minSegX = startX < endX ? startX : endX;
		var maxSegX = startX > endX ? startX : endX;
		var minSegY = startY < endY ? startY : endY;
		var maxSegY = startY > endY ? startY : endY;

		var minCx = ClampCellXRaw(minSegX - expandRaw);
		var maxCx = ClampCellXRaw(maxSegX + expandRaw);
		var minCy = ClampCellYRaw(minSegY - expandRaw);
		var maxCy = ClampCellYRaw(maxSegY + expandRaw);

		var dx = endX - startX;
		var dy = endY - startY;
		var worldHeightRaw = (Int128)GridHeight * _cellSizeRaw;

		for (var cy = minCy; cy <= maxCy; cy++)
		{
			var rowMinCx = minCx;
			var rowMaxCx = maxCx;

			var canClipX = dy != 0 &&
			               Int128.Abs(dx) <= _clipSafeThreshold &&
			               Int128.Abs(dy) <= _clipSafeThreshold &&
			               !(cy == 0 && minSegY < 0) &&
			               !(cy == GridHeight - 1 && maxSegY >= worldHeightRaw);

			if (canClipX)
			{
				var rowLowY = (Int128)cy * _cellSizeRaw - expandRaw;
				var rowHighY = (Int128)(cy + 1) * _cellSizeRaw + expandRaw;
				var yA = minSegY > rowLowY ? minSegY : rowLowY;
				var yB = maxSegY < rowHighY ? maxSegY : rowHighY;

				var absDy = dy > 0 ? dy : -dy;
				var signedDx = dy > 0 ? dx : -dx;
				var relA = dy > 0 ? yA - startY : startY - yA;
				var relB = dy > 0 ? yB - startY : startY - yB;

				if (Int128.Abs(relA) <= _clipSafeThreshold && Int128.Abs(relB) <= _clipSafeThreshold)
				{
					var numA = relA * signedDx;
					var numB = relB * signedDx;

					var xALo = startX + DivFloor(numA, absDy);
					var xAHi = startX + DivCeil(numA, absDy);
					var xBLo = startX + DivFloor(numB, absDy);
					var xBHi = startX + DivCeil(numB, absDy);

					var xLo = xALo < xBLo ? xALo : xBLo;
					var xHi = xAHi > xBHi ? xAHi : xBHi;

					var clippedMinCx = ClampCellXRaw(xLo - expandRaw);
					var clippedMaxCx = ClampCellXRaw(xHi + expandRaw);
					if (clippedMinCx > rowMinCx) rowMinCx = clippedMinCx;
					if (clippedMaxCx < rowMaxCx) rowMaxCx = clippedMaxCx;
				}
			}

			var rowOffset = cy * GridWidth;
			for (var cx = rowMinCx; cx <= rowMaxCx; cx++)
			{
				for (var i = _cellHeads[rowOffset + cx]; i >= 0; i = _nextEntry[i])
					TestSegmentEntry(in entries[i], start, end, halfWidth.m_rawValue, includeTargetRadius, ref localFilter, results);
			}
		}

		for (var i = 0; i < _largeEntries.Count; i++)
			TestSegmentEntry(in entries[_largeEntries[i]], start, end, halfWidth.m_rawValue, includeTargetRadius, ref localFilter, results);

		results.Sort(CompareSegmentHits);
		return results.Count;
	}

	public int QueryAabb(
		Vector2d min,
		Vector2d max,
		List<SpatialUnitEntry> results,
		bool includeTargetRadius = true)
		=> QueryAabb(min, max, default(AnyUnitFilter), results, includeTargetRadius);

	public int QueryAabb(
		Vector2d min,
		Vector2d max,
		Func<SpatialUnitEntry, bool> predicate,
		List<SpatialUnitEntry> results,
		bool includeTargetRadius = true)
	{
		ArgumentNullException.ThrowIfNull(predicate);
		return QueryAabb(min, max, new PredicateUnitFilter(predicate), results, includeTargetRadius);
	}

	public int QueryAabb<TFilter>(
		Vector2d min,
		Vector2d max,
		in TFilter filter,
		List<SpatialUnitEntry> results,
		bool includeTargetRadius = true)
		where TFilter : struct, ISpatialUnitFilter
	{
		if (min.X > max.X || min.Y > max.Y)
			throw new ArgumentException("AABB min must be less than or equal to max on both axes.");
		ArgumentNullException.ThrowIfNull(results);

		results.Clear();
		if (!_initialized || _entries.Count == 0) return 0;

		var localFilter = filter;
		var entries = CollectionsMarshal.AsSpan(_entries);
		var expandRaw = includeTargetRadius ? (Int128)MaxRegularRadius.m_rawValue : 0;

		var minCx = ClampCellXRaw(min.X.m_rawValue - expandRaw);
		var maxCx = ClampCellXRaw(max.X.m_rawValue + expandRaw);
		var minCy = ClampCellYRaw(min.Y.m_rawValue - expandRaw);
		var maxCy = ClampCellYRaw(max.Y.m_rawValue + expandRaw);

		for (var cy = minCy; cy <= maxCy; cy++)
		{
			var rowOffset = cy * GridWidth;
			for (var cx = minCx; cx <= maxCx; cx++)
			{
				for (var i = _cellHeads[rowOffset + cx]; i >= 0; i = _nextEntry[i])
					TestAabbEntry(in entries[i], min, max, includeTargetRadius, ref localFilter, results);
			}
		}

		for (var i = 0; i < _largeEntries.Count; i++)
			TestAabbEntry(in entries[_largeEntries[i]], min, max, includeTargetRadius, ref localFilter, results);

		results.Sort(CompareEntries);
		return results.Count;
	}

	private void EnsureInitialized(GameWorld gameWorld)
	{
		if (!_initialized) Rebuild(gameWorld);
	}

	private void VisitCellNearest<TFilter>(
		int cx,
		int cy,
		ReadOnlySpan<SpatialUnitEntry> entries,
		Vector2d center,
		long maxRangeRaw,
		bool includeTargetRadius,
		ref TFilter filter,
		ref bool found,
		ref UInt128 bestDistSq,
		ref SpatialUnitEntry nearest)
		where TFilter : struct, ISpatialUnitFilter
	{
		for (var i = _cellHeads[cy * GridWidth + cx]; i >= 0; i = _nextEntry[i])
			ConsiderNearestEntry(in entries[i], center, maxRangeRaw, includeTargetRadius, ref filter, ref found, ref bestDistSq, ref nearest);
	}

	private static void TestCircleEntry<TFilter>(
		in SpatialUnitEntry entry,
		Vector2d center,
		long radiusRaw,
		bool includeTargetRadius,
		ref TFilter filter,
		List<SpatialUnitEntry> results)
		where TFilter : struct, ISpatialUnitFilter
	{
		var limitRaw = (Int128)radiusRaw + (includeTargetRadius ? entry.Radius.m_rawValue : 0);
		var dx = (Int128)entry.Position.X.m_rawValue - center.X.m_rawValue;
		var dy = (Int128)entry.Position.Y.m_rawValue - center.Y.m_rawValue;

		if (Int128.Abs(dx) > limitRaw || Int128.Abs(dy) > limitRaw) return;
		if (SquareAbs(dx) + SquareAbs(dy) > SquareAbs(limitRaw)) return;
		if (!filter.Matches(in entry)) return;

		results.Add(entry);
	}

	private static void ConsiderNearestEntry<TFilter>(
		in SpatialUnitEntry entry,
		Vector2d center,
		long maxRangeRaw,
		bool includeTargetRadius,
		ref TFilter filter,
		ref bool found,
		ref UInt128 bestDistSq,
		ref SpatialUnitEntry nearest)
		where TFilter : struct, ISpatialUnitFilter
	{
		var limitRaw = (Int128)maxRangeRaw + (includeTargetRadius ? entry.Radius.m_rawValue : 0);
		var dx = (Int128)entry.Position.X.m_rawValue - center.X.m_rawValue;
		var dy = (Int128)entry.Position.Y.m_rawValue - center.Y.m_rawValue;

		if (Int128.Abs(dx) > limitRaw || Int128.Abs(dy) > limitRaw) return;

		var distSq = SquareAbs(dx) + SquareAbs(dy);
		if (distSq > SquareAbs(limitRaw)) return;

		if (found)
		{
			if (distSq > bestDistSq) return;
			if (distSq == bestDistSq && CompareEntries(entry, nearest) >= 0) return;
		}

		if (!filter.Matches(in entry)) return;

		found = true;
		bestDistSq = distSq;
		nearest = entry;
	}

	private static void TestSegmentEntry<TFilter>(
		in SpatialUnitEntry entry,
		Vector2d start,
		Vector2d end,
		long halfWidthRaw,
		bool includeTargetRadius,
		ref TFilter filter,
		List<SegmentHit> results)
		where TFilter : struct, ISpatialUnitFilter
	{
		if (!filter.Matches(in entry)) return;

		var hitRadiusRaw = (Int128)halfWidthRaw + (includeTargetRadius ? entry.Radius.m_rawValue : 0);
		if (TryIntersectSegment(start, end, entry.Position, hitRadiusRaw, out var impactT, out var distance))
			results.Add(new SegmentHit(entry, impactT, distance));
	}

	private static void TestAabbEntry<TFilter>(
		in SpatialUnitEntry entry,
		Vector2d min,
		Vector2d max,
		bool includeTargetRadius,
		ref TFilter filter,
		List<SpatialUnitEntry> results)
		where TFilter : struct, ISpatialUnitFilter
	{
		var r = includeTargetRadius ? (Int128)entry.Radius.m_rawValue : 0;
		var x = (Int128)entry.Position.X.m_rawValue;
		var y = (Int128)entry.Position.Y.m_rawValue;

		if (x + r < min.X.m_rawValue || x - r > max.X.m_rawValue ||
		    y + r < min.Y.m_rawValue || y - r > max.Y.m_rawValue)
			return;

		if (!filter.Matches(in entry)) return;

		results.Add(entry);
	}

	internal static bool TryIntersectSegment(
		Vector2d start,
		Vector2d end,
		Vector2d center,
		Int128 hitRadiusRaw,
		out Fixed64 impactT,
		out Fixed64 distance)
	{
		var abx = (Int128)end.X.m_rawValue - start.X.m_rawValue;
		var aby = (Int128)end.Y.m_rawValue - start.Y.m_rawValue;
		var apx = (Int128)center.X.m_rawValue - start.X.m_rawValue;
		var apy = (Int128)center.Y.m_rawValue - start.Y.m_rawValue;

		var abLenSq = SquareAbs(abx) + SquareAbs(aby);
		var apLenSq = SquareAbs(apx) + SquareAbs(apy);
		var hitRadiusSq = SquareAbs(hitRadiusRaw);

		if (abLenSq == 0)
		{
			if (apLenSq > hitRadiusSq)
			{
				impactT = Fixed64.Zero;
				distance = Fixed64.Zero;
				return false;
			}

			impactT = Fixed64.Zero;
			distance = Fixed64.FromRaw((long)UInt128Sqrt(apLenSq));
			return true;
		}

		var dot = apx * abx + apy * aby;
		UInt128 distSq;
		Int128 abLenRaw = 0;
		Int128 projDistRaw = 0;
		UInt128 perpDistSq = 0;
		var hasProjection = false;

		if (dot <= 0)
		{
			distSq = apLenSq;
		}
		else if ((UInt128)dot >= abLenSq)
		{
			distSq = DistanceSquaredRaw(center, end);
		}
		else
		{
			abLenRaw = (Int128)UInt128Sqrt(abLenSq);
			projDistRaw = dot / abLenRaw;
			var projSq = SquareAbs(projDistRaw);
			perpDistSq = apLenSq > projSq ? apLenSq - projSq : 0;
			distSq = perpDistSq;
			hasProjection = true;
		}

		if (distSq > hitRadiusSq)
		{
			impactT = Fixed64.Zero;
			distance = Fixed64.Zero;
			return false;
		}

		distance = Fixed64.FromRaw((long)UInt128Sqrt(distSq));

		if (apLenSq <= hitRadiusSq)
		{
			impactT = Fixed64.Zero;
			return true;
		}

		if (!hasProjection)
		{
			abLenRaw = (Int128)UInt128Sqrt(abLenSq);
			projDistRaw = dot / abLenRaw;
			var projSq = SquareAbs(projDistRaw);
			perpDistSq = apLenSq > projSq ? apLenSq - projSq : 0;
		}

		var chordHalfRaw = hitRadiusSq > perpDistSq ? (Int128)UInt128Sqrt(hitRadiusSq - perpDistSq) : 0;
		var enterDistRaw = projDistRaw - chordHalfRaw;
		if (enterDistRaw < 0) enterDistRaw = 0;
		else if (enterDistRaw > abLenRaw) enterDistRaw = abLenRaw;

		impactT = RatioToFixed64(enterDistRaw, abLenRaw);
		return true;
	}

	private int ClampCellXRaw(Int128 rawX) => ClampCellRaw(rawX, GridWidth);

	private int ClampCellYRaw(Int128 rawY) => ClampCellRaw(rawY, GridHeight);

	private int ClampCellRaw(Int128 rawCoord, int gridDimension)
	{
		if (rawCoord <= 0) return 0;
		var maxCell = gridDimension - 1;
		if (maxCell <= 0) return 0;
		var cell = rawCoord / _cellSizeRaw;
		return cell >= maxCell ? maxCell : (int)cell;
	}

	internal static UInt128 DistanceSquaredRaw(Vector2d a, Vector2d b)
	{
		var dx = (Int128)a.X.m_rawValue - b.X.m_rawValue;
		var dy = (Int128)a.Y.m_rawValue - b.Y.m_rawValue;
		return SquareAbs(dx) + SquareAbs(dy);
	}

	internal static UInt128 SquareAbs(Int128 value)
	{
		var abs = value < 0 ? (UInt128)(-value) : (UInt128)value;
		return abs * abs;
	}

	internal static UInt128 UInt128Sqrt(UInt128 n)
	{
		if (n <= 1) return n;

		var bit = UInt128.One << 126;
		while (bit > n) bit >>= 2;

		var result = UInt128.Zero;
		while (bit != UInt128.Zero)
		{
			if (n >= result + bit)
			{
				n -= result + bit;
				result = (result >> 1) + bit;
			}
			else
			{
				result >>= 1;
			}

			bit >>= 2;
		}

		return result;
	}

	private static Fixed64 RatioToFixed64(Int128 numerator, Int128 denominator)
	{
		if (denominator <= 0 || numerator <= 0) return Fixed64.Zero;
		if (numerator >= denominator) return Fixed64.One;

		while (denominator > _ratioShiftThreshold)
		{
			numerator >>= 16;
			denominator >>= 16;
		}

		if (denominator <= 0) return Fixed64.Zero;
		var scaled = (numerator * Fixed64.One.m_rawValue) / denominator;
		return Fixed64.FromRaw((long)scaled);
	}

	private static Int128 DivFloor(Int128 numerator, Int128 positiveDenominator)
	{
		var q = numerator / positiveDenominator;
		var r = numerator % positiveDenominator;
		if (r < 0) q--;
		return q;
	}

	private static Int128 DivCeil(Int128 numerator, Int128 positiveDenominator)
	{
		var q = numerator / positiveDenominator;
		var r = numerator % positiveDenominator;
		if (r > 0) q++;
		return q;
	}

	private static int CompareEntries(SpatialUnitEntry left, SpatialUnitEntry right)
	{
		var idCompare = left.StableId.CompareTo(right.StableId);
		if (idCompare != 0) return idCompare;
		var xCompare = left.Position.X.CompareTo(right.Position.X);
		if (xCompare != 0) return xCompare;
		return left.Position.Y.CompareTo(right.Position.Y);
	}

	private struct CollectUnitsForEach(GameWorld gameWorld, List<SpatialUnitEntry> entries)
		: IForEachWithEntity<TransformComponent, HealthComponent, OwnerComponent>
	{
		public void Update(Entity entity, ref TransformComponent transform, ref HealthComponent health, ref OwnerComponent owner)
		{
			if (health.Health <= 0) return;

			Fixed64 radius;
			bool enableCollision;
			if (entity.TryGet<CollisionComponent>(out var collision))
			{
				radius = (Fixed64)Math.Max(0, collision.Radius);
				enableCollision = collision.EnableCollision;
			}
			else
			{
				radius = Fixed64.Zero;
				enableCollision = false;
			}

			var layer = entity.TryGet<SpatialLayerComponent>(out var layerComponent)
				? layerComponent.CurrentLayer
				: SpatialLayer.Ground;

			gameWorld.Units.TryGet(entity, out var unitId);
			gameWorld.TryGetStableId(entity, out var stableId);

			entries.Add(new SpatialUnitEntry(
				entity,
				unitId,
				stableId,
				transform.Position,
				radius,
				owner.PlayerId,
				layer,
				enableCollision));
		}
	}

	private static int CompareSegmentHits(SegmentHit left, SegmentHit right)
	{
		var tCompare = left.ImpactT.CompareTo(right.ImpactT);
		if (tCompare != 0) return tCompare;
		var distCompare = left.Distance.CompareTo(right.Distance);
		if (distCompare != 0) return distCompare;
		return CompareEntries(left.Entry, right.Entry);
	}
}
