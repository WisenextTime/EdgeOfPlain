using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Spatial;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using Xunit;
using ContentTurretsTrait = EdgeOfPlain.Content.Base.Definitions.Traits.TurretsTrait;
using ContentTurretDef = EdgeOfPlain.Content.Base.Definitions.Turrets.TurretDef;
using ContentProjectileDef = EdgeOfPlain.Content.Base.Definitions.Turrets.ProjectileDef;
using ContentFlightDeliveryDef = EdgeOfPlain.Content.Base.Definitions.Turrets.FlightDeliveryDef;
using ContentInstantDeliveryDef = EdgeOfPlain.Content.Base.Definitions.Turrets.InstantDeliveryDef;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class UnitSpatialIndexTests
{
	private readonly GameContent _content = TestBlueprints.CreateAndSeal();

	private ProjectileCatalog Projectiles => _content.GetOrAddExtension(static () => new ProjectileCatalog());

	[Fact]
	public void RebuildIndexesAliveUnitsIncludingNonCollidingAndExcludesTurretsProjectilesBeamsAndDead()
	{
		using var gameWorld = new GameWorld(GameMap.Build(new Map(16, 16), _content), _content);

		var groundDef = TestBlueprints.Unit("ground", moveType: PassageMask.Ground, radius: 12, enableCollision: true);
		var airDef = TestBlueprints.Unit("air", moveType: PassageMask.Air, radius: 10, enableCollision: false);
		var deadDef = TestBlueprints.Unit("dead", moveType: PassageMask.Ground, radius: 12, enableCollision: true);
		var tankDef = new EntityDef("tank")
		{
			MaxHealth = 100,
			Texture = "tank",
			Traits =
			[
				new ContentTurretsTrait
				{
					Turrets =
					[
						new ContentTurretDef
						{
							Offset = new Vector2d((Fixed64)8, Fixed64.Zero),
							TurnSpeed = (Fixed64)2,
							Range = (Fixed64)120,
							Delay = (Fixed64)1,
						},
					],
				},
			],
		};

		var ground = gameWorld.SpawnEntity(groundDef, At(100, 100), ownerPlayerId: 1);
		var air = gameWorld.SpawnEntity(airDef, At(140, 100), ownerPlayerId: 2);
		var dead = gameWorld.SpawnEntity(deadDef, At(180, 100), ownerPlayerId: 1);
		var deadHealth = dead.Get<HealthComponent>();
		deadHealth.Health = 0;
		dead.Set(deadHealth);

		var tank = gameWorld.SpawnEntity(tankDef, At(220, 100), ownerPlayerId: 1);
		Assert.Single(TurretHierarchy.GetOrCreate(gameWorld).GetChildren(gameWorld, tank));

		var projId = Projectiles.Register("spatial:shell", new ContentProjectileDef
		{
			DirectDamage = 10,
			Delivery = new ContentFlightDeliveryDef { Speed = (Fixed64)100, Lifetime = (Fixed64)2 },
		});
		Projectiles.Get(projId).CreateFlightEntity(
			gameWorld.World,
			new Vector2d((Fixed64)100, (Fixed64)120),
			Fixed64.Zero,
			ownerPlayerId: 1,
			sourceUnitId: UnitId.Invalid,
			ProjectileTarget.Ground(new Vector2d((Fixed64)200, (Fixed64)120)),
			gameWorld.AllocateSimulationId());

		var beamId = Projectiles.Register("spatial:beam", new ContentProjectileDef
		{
			DirectDamage = 10,
			Delivery = new ContentInstantDeliveryDef { BeamDuration = (Fixed64)1 },
		});
		Projectiles.Get(beamId).CreateBeamEffect(
			gameWorld.World,
			Vector2d.Zero,
			new Vector2d((Fixed64)100, (Fixed64)100),
			gameWorld.AllocateSimulationId());

		var index = UnitSpatialIndex.GetOrCreate(gameWorld);
		Assert.Equal(3, index.Count);
		Assert.Equal(0, index.LargeCount);

		var results = new List<SpatialUnitEntry>();
		index.QueryCircle(new Vector2d((Fixed64)160, (Fixed64)100), (Fixed64)200, results);

		Assert.Equal(3, results.Count);
		var indexedEntities = results.Select(static e => e.Entity).ToHashSet();
		Assert.Contains(ground, indexedEntities);
		Assert.Contains(air, indexedEntities);
		Assert.Contains(tank, indexedEntities);
		Assert.DoesNotContain(dead, indexedEntities);

		var airEntry = results.Single(e => e.Entity == air);
		Assert.False(airEntry.EnableCollision);
		Assert.Equal(SpatialLayer.Air, airEntry.Layer);
		Assert.Equal(2, airEntry.OwnerPlayerId);
	}

	[Fact]
	public void QueryCircleRespectsTargetRadiusFiltersAndDeterministicOrdering()
	{
		using var gameWorld = new GameWorld(GameMap.Build(new Map(16, 16), _content), _content);
		var groundDef = TestBlueprints.Unit("ground", moveType: PassageMask.Ground, radius: 16);
		var airDef = TestBlueprints.Unit("air", moveType: PassageMask.Air, radius: 10, enableCollision: false);

		var u1 = gameWorld.SpawnEntity(groundDef, At(100, 100), ownerPlayerId: 1);
		var u2 = gameWorld.SpawnEntity(groundDef, At(140, 100), ownerPlayerId: 2); // distance 40, edge at 24
		var u3 = gameWorld.SpawnEntity(airDef, At(115, 100), ownerPlayerId: 2); // distance 15

		Assert.True(gameWorld.Units.TryGet(u1, out var id1));
		Assert.True(gameWorld.Units.TryGet(u2, out var id2));
		Assert.True(gameWorld.Units.TryGet(u3, out var id3));

		var index = UnitSpatialIndex.GetOrCreate(gameWorld);
		var results = new List<SpatialUnitEntry>();

		// Radius 25 reaches u2 only when target radius (16) is included.
		index.QueryCircle(new Vector2d((Fixed64)100, (Fixed64)100), (Fixed64)25, results, includeTargetRadius: true);
		Assert.Equal([id1, id2, id3], results.Select(static e => e.UnitId).ToArray());

		index.QueryCircle(new Vector2d((Fixed64)100, (Fixed64)100), (Fixed64)25, results, includeTargetRadius: false);
		Assert.Equal([id1, id3], results.Select(static e => e.UnitId).ToArray());

		// SpatialLayerUnitFilter with excludeUnit
		var filter = new SpatialLayerUnitFilter(SpatialLayer.Ground, excludeUnit: id1);
		index.QueryCircle(new Vector2d((Fixed64)100, (Fixed64)100), (Fixed64)50, in filter, results);
		Assert.Equal([id2], results.Select(static e => e.UnitId).ToArray());

		// Predicate overload
		index.QueryCircle(new Vector2d((Fixed64)100, (Fixed64)100), (Fixed64)50, static e => e.OwnerPlayerId == 2, results);
		Assert.Equal([id2, id3], results.Select(static e => e.UnitId).ToArray());
	}

	[Fact]
	public void TryFindNearestSearchesMultipleRingsEarlyOutsAndBreaksTiesByStableId()
	{
		using var gameWorld = new GameWorld(GameMap.Build(new Map(32, 32), _content), _content);
		var def = TestBlueprints.Unit("u", radius: 10);

		// Empty index returns false.
		var emptyIndex = UnitSpatialIndex.GetOrCreate(gameWorld);
		Assert.False(emptyIndex.TryFindNearest(Vector2d.Zero, (Fixed64)200, out _));

		// Two equidistant units in different cells (ring 1+): smaller StableId wins tie.
		var first = gameWorld.SpawnEntity(def, At(500, 300), ownerPlayerId: 1);
		var second = gameWorld.SpawnEntity(def, At(300, 500), ownerPlayerId: 1);
		// Farther unit several rings out (must not override closer tie).
		gameWorld.SpawnEntity(def, At(900, 900), ownerPlayerId: 1);

		Assert.True(gameWorld.Units.TryGet(first, out var firstId));
		Assert.True(gameWorld.Units.TryGet(second, out var secondId));
		Assert.True(firstId.Value < secondId.Value);

		var index = UnitSpatialIndex.GetOrCreate(gameWorld);
		index.Rebuild(gameWorld);

		var origin = new Vector2d((Fixed64)300, (Fixed64)300);
		Assert.True(index.TryFindNearest(origin, (Fixed64)250, out var nearest, includeTargetRadius: false));
		Assert.Equal(firstId, nearest.UnitId);

		// Excluding first yields second.
		Assert.True(index.TryFindNearest(origin, (Fixed64)250, e => e.UnitId != firstId, out nearest, includeTargetRadius: false));
		Assert.Equal(secondId, nearest.UnitId);

		// Range just short of 200 misses without target radius, hits with target radius (10).
		Assert.False(index.TryFindNearest(origin, (Fixed64)195, out _, includeTargetRadius: false));
		Assert.True(index.TryFindNearest(origin, (Fixed64)195, out nearest, includeTargetRadius: true));
		Assert.Equal(firstId, nearest.UnitId);
	}

	[Fact]
	public void QuerySegmentOrdersByImpactTEdgeCasesAndDiagonalClipping()
	{
		using var gameWorld = new GameWorld(GameMap.Build(new Map(32, 32), _content), _content);
		var smallDef = TestBlueprints.Unit("small", radius: 5);
		var largeDef = TestBlueprints.Unit("large", radius: 40);

		// Small unit center is at x=100 (front edge 95).
		// Large unit center is at x=120 (front edge 80) -> MUST be hit FIRST despite farther center!
		var small = gameWorld.SpawnEntity(smallDef, At(100, 50), ownerPlayerId: 1);
		var large = gameWorld.SpawnEntity(largeDef, At(120, 50), ownerPlayerId: 1);

		// Grazing unit centered at y=70 with radius 10 (edge at y=60); halfWidth=10 touches exactly at y=60.
		var graze = gameWorld.SpawnEntity(TestBlueprints.Unit("graze", radius: 10), At(200, 70), ownerPlayerId: 1);

		// Unit overlapping segment start -> ImpactT must be 0.
		var atStart = gameWorld.SpawnEntity(TestBlueprints.Unit("atStart", radius: 12), At(5, 50), ownerPlayerId: 1);

		var index = UnitSpatialIndex.GetOrCreate(gameWorld);
		var hits = new List<SegmentHit>();

		index.QuerySegment(
			new Vector2d(Fixed64.Zero, (Fixed64)50),
			new Vector2d((Fixed64)250, (Fixed64)50),
			(Fixed64)10,
			hits);

		Assert.Equal(4, hits.Count);
		Assert.Equal(atStart, hits[0].Entry.Entity);
		Assert.Equal(Fixed64.Zero, hits[0].ImpactT);
		Assert.Equal(large, hits[1].Entry.Entity);
		Assert.Equal(small, hits[2].Entry.Entity);
		Assert.Equal(graze, hits[3].Entry.Entity);
		Assert.True(hits[1].ImpactT < hits[2].ImpactT);
		Assert.Equal((Fixed64)20, hits[3].Distance);

		// Degenerate zero-length segment acts as circle check with ImpactT == 0.
		index.QuerySegment(
			new Vector2d((Fixed64)120, (Fixed64)50),
			new Vector2d((Fixed64)120, (Fixed64)50),
			Fixed64.Zero,
			hits);
		var singleHit = Assert.Single(hits);
		Assert.Equal(large, singleHit.Entry.Entity);
		Assert.Equal(Fixed64.Zero, singleHit.ImpactT);
		Assert.Equal(Fixed64.Zero, singleHit.Distance);

		// Long diagonal segment spanning many cells: verify row-slab clipping keeps diagonal hits and misses off-diagonal.
		using var diagWorld = new GameWorld(GameMap.Build(new Map(64, 64), _content), _content);
		var diagDef = TestBlueprints.Unit("diag", radius: 8);
		var expected = new List<UnitId>();
		for (var i = 1; i <= 6; i++)
		{
			var coord = i * 250;
			var onLine = diagWorld.SpawnEntity(diagDef, At(coord, coord), ownerPlayerId: 1);
			diagWorld.Units.TryGet(onLine, out var onLineId);
			expected.Add(onLineId);

			// Far off-diagonal distractor in same Y row.
			diagWorld.SpawnEntity(diagDef, At(coord + 400, coord), ownerPlayerId: 1);
		}

		var diagIndex = UnitSpatialIndex.GetOrCreate(diagWorld);
		diagIndex.QuerySegment(
			Vector2d.Zero,
			new Vector2d((Fixed64)1800, (Fixed64)1800),
			(Fixed64)2,
			hits);

		Assert.Equal(expected, hits.Select(static h => h.Entry.UnitId).ToArray());
	}

	[Fact]
	public void QueryAabbRespectsRadiusAndValidatesBounds()
	{
		using var gameWorld = new GameWorld(GameMap.Build(new Map(16, 16), _content), _content);
		var def = TestBlueprints.Unit("u", radius: 15);
		var inside = gameWorld.SpawnEntity(def, At(100, 100), ownerPlayerId: 1);
		var edge = gameWorld.SpawnEntity(def, At(130, 100), ownerPlayerId: 1); // overlaps maxX=120 with radius 15
		gameWorld.SpawnEntity(def, At(140, 100), ownerPlayerId: 1);

		var index = UnitSpatialIndex.GetOrCreate(gameWorld);
		var results = new List<SpatialUnitEntry>();

		index.QueryAabb(new Vector2d((Fixed64)80, (Fixed64)80), new Vector2d((Fixed64)120, (Fixed64)120), results, includeTargetRadius: true);
		Assert.Equal([inside, edge], results.Select(static e => e.Entity).ToArray());

		index.QueryAabb(new Vector2d((Fixed64)80, (Fixed64)80), new Vector2d((Fixed64)120, (Fixed64)120), results, includeTargetRadius: false);
		Assert.Equal([inside], results.Select(static e => e.Entity).ToArray());

		Assert.Throws<ArgumentException>(() =>
			index.QueryAabb(new Vector2d((Fixed64)120, (Fixed64)80), new Vector2d((Fixed64)80, (Fixed64)120), results));
	}

	[Fact]
	public void LargeRadiusUnitsAreTrackedSeparatelyAndFoundByAllQueries()
	{
		using var gameWorld = new GameWorld(GameMap.Build(new Map(16, 16), _content), _content);
		var regular = gameWorld.SpawnEntity(TestBlueprints.Unit("small", radius: 12), At(200, 200), ownerPlayerId: 1);
		var giant = gameWorld.SpawnEntity(TestBlueprints.Unit("giant", radius: 200), At(400, 200), ownerPlayerId: 1);

		var index = UnitSpatialIndex.GetOrCreate(gameWorld, cellSize: 128);
		Assert.Equal(2, index.Count);
		Assert.Equal(1, index.LargeCount);
		Assert.Equal((Fixed64)12, index.MaxRegularRadius);

		var results = new List<SpatialUnitEntry>();
		index.QueryCircle(new Vector2d((Fixed64)210, (Fixed64)200), (Fixed64)5, results, includeTargetRadius: true);
		Assert.Equal([regular, giant], results.Select(static e => e.Entity).ToArray());

		Assert.True(index.TryFindNearest(new Vector2d((Fixed64)250, (Fixed64)200), (Fixed64)10, out var nearest, includeTargetRadius: true));
		Assert.Equal(giant, nearest.Entity);

		var hits = new List<SegmentHit>();
		index.QuerySegment(new Vector2d((Fixed64)220, (Fixed64)260), new Vector2d((Fixed64)260, (Fixed64)260), Fixed64.Zero, hits);
		Assert.Equal(giant, Assert.Single(hits).Entry.Entity);

		index.QueryAabb(new Vector2d((Fixed64)205, (Fixed64)205), new Vector2d((Fixed64)215, (Fixed64)215), results, includeTargetRadius: true);
		Assert.Equal([regular, giant], results.Select(static e => e.Entity).ToArray());
	}

	[Fact]
	public void OutOfBoundsUnitsAndLargeCoordinatesWorkWithoutOverflow()
	{
		using var gameWorld = new GameWorld(GameMap.Build(new Map(8, 8), _content), _content);
		var def = TestBlueprints.Unit("u", radius: 10);

		var neg = gameWorld.SpawnEntity(def, At(-200, -150), ownerPlayerId: 1);
		var far = gameWorld.SpawnEntity(def, At(50000, 50000), ownerPlayerId: 1);
		var far2 = gameWorld.SpawnEntity(def, At(50040, 50000), ownerPlayerId: 1);

		var index = UnitSpatialIndex.GetOrCreate(gameWorld);
		var results = new List<SpatialUnitEntry>();
		var hits = new List<SegmentHit>();

		// Negative out-of-bounds unit found by all 4 queries.
		index.QueryCircle(new Vector2d((Fixed64)(-200), (Fixed64)(-150)), (Fixed64)20, results);
		Assert.Equal([neg], results.Select(static e => e.Entity).ToArray());
		Assert.True(index.TryFindNearest(new Vector2d((Fixed64)(-180), (Fixed64)(-150)), (Fixed64)40, out var nearNeg));
		Assert.Equal(neg, nearNeg.Entity);
		index.QuerySegment(new Vector2d((Fixed64)(-250), (Fixed64)(-150)), new Vector2d((Fixed64)(-150), (Fixed64)(-150)), Fixed64.Zero, hits);
		Assert.Equal(neg, Assert.Single(hits).Entry.Entity);
		index.QueryAabb(new Vector2d((Fixed64)(-210), (Fixed64)(-160)), new Vector2d((Fixed64)(-190), (Fixed64)(-140)), results);
		Assert.Equal([neg], results.Select(static e => e.Entity).ToArray());

		// Large coordinates (50000+) where naive Fixed64 squaring overflows still work accurately.
		index.QueryCircle(new Vector2d((Fixed64)50000, (Fixed64)50000), (Fixed64)50, results);
		Assert.Equal([far, far2], results.Select(static e => e.Entity).ToArray());
		Assert.True(index.TryFindNearest(new Vector2d((Fixed64)50005, (Fixed64)50000), (Fixed64)100, out var nearFar));
		Assert.Equal(far, nearFar.Entity);
		index.QuerySegment(
			new Vector2d((Fixed64)49950, (Fixed64)50000),
			new Vector2d((Fixed64)50100, (Fixed64)50000),
			(Fixed64)5,
			hits);
		Assert.Equal([far, far2], hits.Select(static h => h.Entry.Entity).ToArray());
	}

	[Fact]
	public void ResultsAreInvariantAcrossDifferentCellSizes()
	{
		using var gameWorld = new GameWorld(GameMap.Build(new Map(32, 32), _content), _content);
		var def = TestBlueprints.Unit("u", radius: 14);

		for (var i = 0; i < 12; i++)
			gameWorld.SpawnEntity(def, At(100 + i * 53, 120 + (i % 4) * 67), ownerPlayerId: i % 2);

		var smallCellIndex = new UnitSpatialIndex(cellSize: 32);
		var largeCellIndex = new UnitSpatialIndex(cellSize: 128);
		smallCellIndex.Rebuild(gameWorld);
		largeCellIndex.Rebuild(gameWorld);

		var center = new Vector2d((Fixed64)320, (Fixed64)200);
		var cSmall = new List<SpatialUnitEntry>();
		var cLarge = new List<SpatialUnitEntry>();
		smallCellIndex.QueryCircle(center, (Fixed64)260, cSmall);
		largeCellIndex.QueryCircle(center, (Fixed64)260, cLarge);
		Assert.Equal(cSmall, cLarge);

		Assert.Equal(
			smallCellIndex.TryFindNearest(center, (Fixed64)400, out var nSmall),
			largeCellIndex.TryFindNearest(center, (Fixed64)400, out var nLarge));
		Assert.Equal(nSmall, nLarge);

		var sSmall = new List<SegmentHit>();
		var sLarge = new List<SegmentHit>();
		smallCellIndex.QuerySegment(
			new Vector2d((Fixed64)50, (Fixed64)100),
			new Vector2d((Fixed64)750, (Fixed64)350),
			(Fixed64)20,
			sSmall);
		largeCellIndex.QuerySegment(
			new Vector2d((Fixed64)50, (Fixed64)100),
			new Vector2d((Fixed64)750, (Fixed64)350),
			(Fixed64)20,
			sLarge);
		Assert.Equal(sSmall, sLarge);
	}

	[Fact]
	public async Task SystemRebuildsAfterMovementAndSnapshotRestoreLazilyInitializesIndex()
	{
		var content = TestBlueprints.CreateAndSeal();
		content.Systems.RegisterFrameSystem(new UnitSpatialIndexSystem());

		using var source = new GameCore(content);
		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(16, 16), content));
		var def = TestBlueprints.Unit("mover", radius: 10);
		var unit = sourceWorld.SpawnEntity(def, At(100, 100), ownerPlayerId: 1);
		Assert.True(sourceWorld.Units.TryGet(unit, out var unitId));

		sourceWorld.RunFrameSystems((Fixed64)0.1);
		var sourceIndex = UnitSpatialIndex.TryGet(sourceWorld);
		Assert.NotNull(sourceIndex);
		Assert.Equal(1, sourceIndex.Count);

		// Move unit and run system again; index must reflect new position.
		var moved = unit.Get<TransformComponent>();
		moved.Position = new Vector2d((Fixed64)300, (Fixed64)200);
		unit.Set(moved);
		sourceWorld.RunFrameSystems((Fixed64)0.1);

		var results = new List<SpatialUnitEntry>();
		sourceIndex.QueryCircle(new Vector2d((Fixed64)300, (Fixed64)200), (Fixed64)20, results);
		Assert.Equal(unitId, Assert.Single(results).UnitId);
		sourceIndex.QueryCircle(new Vector2d((Fixed64)100, (Fixed64)100), (Fixed64)20, results);
		Assert.Empty(results);

		// Snapshot round-trip: restored world lazily initializes a fresh index with restored state.
		source.Pause();
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, content, TestContext.Current.CancellationToken);

		using var target = new GameCore(content);
		var restoredWorld = target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Null(UnitSpatialIndex.TryGet(restoredWorld));
		var restoredIndex = UnitSpatialIndex.GetOrCreate(restoredWorld);
		Assert.Equal(1, restoredIndex.Count);
		restoredIndex.QueryCircle(new Vector2d((Fixed64)300, (Fixed64)200), (Fixed64)20, results);
		Assert.Equal(unitId, Assert.Single(results).UnitId);
	}

	private static TransformComponent At(int x, int y)
	{
		var pos = new Vector2d((Fixed64)x, (Fixed64)y);
		return new TransformComponent { Position = pos, PreviousPosition = pos };
	}
}
