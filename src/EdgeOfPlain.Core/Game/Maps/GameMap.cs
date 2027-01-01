using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Numerics;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Triggers;
using FixedMathSharp;
using Zio;

namespace EdgeOfPlain.Core.Game.Maps;

public sealed class GameMap
{
	public const int DefaultChunkSize = 32;
	public const int TileSize = 32;

	private readonly ushort[,] _tiles;
	private readonly int _width;
	private readonly int _height;
	private readonly TerrainDef?[] _terrainGrid;
	private readonly MapTileset[] _tilesets;
	private readonly TileRendererDef[] _renderers;
	private readonly Dictionary<string, TileRendererDef> _renderersById;
	private readonly RegionDef[] _regions;
	private readonly TriggerDef[] _triggers;
	private readonly VariableDef[] _variables;
	private readonly Func<int, int, string?> _getGroupAt;
	private readonly Func<int, int, bool> _isInside;
	private Version _mapVersion = Map.DefaultMapVersion;
	private readonly ContentStore _store;

	private GameMap(
		ushort[,] tiles,
		MapTileset[] tilesets,
		TileRendererDef[] renderers,
		MapChunk[] chunks,
		int chunkSize,
		TriggerProgram program,
		RegionDef[] regions,
		TriggerDef[] triggers,
		VariableDef[] variables,
		ContentStore store)
	{
		_tiles = tiles;
		_width = tiles.GetLength(0);
		_height = tiles.GetLength(1);
		_tilesets = tilesets;
		_renderers = renderers;
		_renderersById = new Dictionary<string, TileRendererDef>(renderers.Length, StringComparer.Ordinal);
		for (var i = 0; i < renderers.Length; i++)
			_renderersById.TryAdd(renderers[i].Id, renderers[i]);
		_regions = regions;
		_triggers = triggers;
		_variables = variables;
		_getGroupAt = GetGroupAt;
		_isInside = IsInside;
		_store = store;
		_terrainGrid = BuildTerrainGrid(_tiles, _width, _height, _tilesets, _store);
		Program = program;
		Chunks = chunks;
		ChunkSize = chunkSize;
		Bounds = new RectangleF(0f, 0f, _width * (float)TileSize, _height * (float)TileSize);
	}

	public int Width => _width;
	public int Height => _height;
	public int ChunkSize { get; }
	public RectangleF Bounds { get; }
	public IReadOnlyList<MapTileset> Tilesets => _tilesets;
	public IReadOnlyList<TileRendererDef> Renderers => _renderers;
	public IReadOnlyList<RegionDef> Regions => _regions;
	public IReadOnlyList<TriggerDef> Triggers => _triggers;
	public IReadOnlyList<MapChunk> Chunks { get; }
	public TriggerProgram Program { get; }

	public static GameMap Build(Map map, GameContent content, int chunkSize = DefaultChunkSize)
	{
		ArgumentNullException.ThrowIfNull(content);
		if (chunkSize <= 0)
			throw new ArgumentOutOfRangeException(nameof(chunkSize), chunkSize, "Chunk size must be positive.");

		var sourceTiles = map.Tiles ?? throw new ArgumentException("Map has no tile grid.", nameof(map));
		var tiles = (ushort[,])sourceTiles.Clone();
		var tilesets = BuildTilesets(map.Tilesets, content.Store);
		var renderers = CollectRenderers(tilesets, content.Store);

		ValidateTiles(tiles, tilesets);

		var triggerProgram = content.Triggers.CompileOrThrow(map, content.Store, content.Localization);
		RegionDef[] regions = map.Regions is null ? [] : [.. map.Regions];
		TriggerDef[] triggers = map.Triggers is null ? [] : [.. map.Triggers];
		VariableDef[] variables = map.Variables is null ? [] : [.. map.Variables];

		var chunks = BuildChunks(tiles.GetLength(0), tiles.GetLength(1), chunkSize);
		return new GameMap(tiles, tilesets, renderers, chunks, chunkSize, triggerProgram,
			regions, triggers, variables, content.Store) { _mapVersion = map.MapVersion };
	}

	public Map Export()
	{
		var map = new Map(0, 0) { Tiles = (ushort[,])_tiles.Clone(), MapVersion = _mapVersion };
		foreach (var tileset in _tilesets)
			map.Tilesets.Add(new TileSetData { FirstGid = tileset.FirstGid, TileSet = tileset.Definition.FullId });
		foreach (var region in _regions) map.Regions.Add(region);
		foreach (var trigger in _triggers) map.Triggers.Add(trigger);
		foreach (var variable in _variables) map.Variables.Add(variable);
		return map;
	}

	public bool IsInside(int tileX, int tileY)
		=> (uint)tileX < (uint)Width && (uint)tileY < (uint)Height;

	public ushort GetTileId(int tileX, int tileY)
	{
		if (!IsInside(tileX, tileY))
			throw new ArgumentOutOfRangeException(nameof(tileX), $"Tile ({tileX},{tileY}) is outside the map.");

		return _tiles[tileX, tileY];
	}

	public MapTile GetTile(int tileX, int tileY)
	{
		if (!IsInside(tileX, tileY))
			throw new ArgumentOutOfRangeException(nameof(tileX), $"Tile ({tileX},{tileY}) is outside the map.");

		return ResolveTile(tileX, tileY, _tiles[tileX, tileY]);
	}

	public bool TryGetTile(int tileX, int tileY, out MapTile tile)
	{
		if (!IsInside(tileX, tileY))
		{
			tile = default;
			return false;
		}

		tile = ResolveTile(tileX, tileY, _tiles[tileX, tileY]);
		return true;
	}

	public bool IsPassable(int tileX, int tileY, PassageMask passage)
		=> GetMoveCost(tileX, tileY, passage) > 0;

	public int GetMoveCost(int tileX, int tileY, PassageMask passage)
		=> IsInside(tileX, tileY) && _terrainGrid[tileY * _width + tileX] is { } terrain
			? terrain.GetMoveCost(passage)
			: 0;

	public PassageMask GetTerrainPassage(int tileX, int tileY)
		=> IsInside(tileX, tileY) && _terrainGrid[tileY * _width + tileX] is { } terrain
			? terrain.Passage
			: PassageMask.None;

	public Vector2d TileToWorld(int tileX, int tileY)
		=> new((Fixed64)(tileX * TileSize), (Fixed64)(tileY * TileSize));

	public Vector2d TileCenter(int tileX, int tileY)
		=> new(((Fixed64)tileX + Fixed64.Half) * (Fixed64)TileSize, ((Fixed64)tileY + Fixed64.Half) * (Fixed64)TileSize);

	public Point WorldToTile(Vector2d world)
		=> new((int)FixedMath.Floor(world.X / (Fixed64)TileSize), (int)FixedMath.Floor(world.Y / (Fixed64)TileSize));

	public RectangleF GetTileBounds(int tileX, int tileY)
		=> new(
			tileX * (float)TileSize,
			tileY * (float)TileSize,
			TileSize,
			TileSize);

	[ThreadStatic]
	private static List<ResolvedTileOverlay>? _overlayScratch;

	public void GetTileOverlays(int tileX, int tileY, List<MapTileOverlay> destination)
	{
		ArgumentNullException.ThrowIfNull(destination);
		destination.Clear();

		if (!IsInside(tileX, tileY))
			return;

		var id = _tiles[tileX, tileY];
		if (id == Map.EmptyGid)
			return;

		var index = FindTilesetIndex(_tilesets, id);
		if (index < 0)
			return;

		var tileset = _tilesets[index];
		var baseLocalId = tileset.LocalId(id);

		var resolved = _overlayScratch ??= [];
		AutoTileResolver.CollectOverlays(tileX, tileY, tileset, baseLocalId, _getGroupAt, _isInside, resolved);

		for (var i = 0; i < resolved.Count; i++)
		{
			var item = resolved[i];
			TileRendererDef? renderer = null;
			if (!string.IsNullOrWhiteSpace(item.Renderer))
			{
				renderer = _store.Get<TileRendererDef>(item.Renderer, tileset.Definition) ??
				           (_renderersById.GetValueOrDefault(item.Renderer)) ??
				           throw new MapException($"Unknow renderer {item.Renderer}");
			}

			destination.Add(new MapTileOverlay(
				tileset,
				item.LocalId,
				tileset.GetUv(item.LocalId),
				renderer,
				item.Priority));
		}
	}

	private string? GetGroupAt(int tileX, int tileY)
	{
		if (!IsInside(tileX, tileY))
			return null;

		var id = _tiles[tileX, tileY];
		if (id == Map.EmptyGid)
			return null;

		var index = FindTilesetIndex(_tilesets, id);
		if (index < 0)
			return null;

		var tileset = _tilesets[index];
		return tileset.GetGroup(tileset.LocalId(id));
	}

	private MapTile ResolveTile(int tileX, int tileY, ushort id)
	{
		if (id == Map.EmptyGid)
			return new MapTile(0, null, -1, -1, -1, RectangleF.Empty, null, null);

		var index = FindTilesetIndex(_tilesets, id);
		if (index < 0)
			throw new InvalidOperationException($"Tile id {id} has no matching tileset.");

		var tileset = _tilesets[index];
		var baseLocalId = tileset.LocalId(id);
		var tileData = tileset.GetTileData(baseLocalId);
		var localId = AutoTileResolver.ResolveLocalId(tileX, tileY, tileset, baseLocalId, _getGroupAt, _isInside);
		var column = localId % tileset.Columns;
		var row = localId / tileset.Columns;

		var terrain = _store.Get<TerrainDef>(tileData.Terrain, tileset.Definition) ??
		              throw new MapException($"Unknow terrain {tileData.Terrain}");

		TileRendererDef? renderer = null;

		if (!string.IsNullOrWhiteSpace(tileData.Renderer))
		{
			renderer = _store.Get<TileRendererDef>(tileData.Renderer, tileset.Definition) ??
			           throw new MapException($"Unknow renderer {tileData.Renderer}");
		}

		return new MapTile(
			id,
			tileset,
			localId,
			column,
			row,
			tileset.GetUv(localId),
			terrain,
			renderer);
	}

	private static MapTileset[] BuildTilesets(List<TileSetData> sources, ContentStore store)
	{
		var result = new List<MapTileset>(sources.Count);

		foreach (var source in sources)
		{
			if (string.IsNullOrWhiteSpace(source.TileSet))
				throw new InvalidOperationException("Map contains a tileset with an empty id.");

			if (source.FirstGid == Map.EmptyGid)
				throw new InvalidOperationException(
					$"Tileset '{source.TileSet}' starts at gid {Map.EmptyGid}, which is reserved for empty tiles; use 1 or later.");

			var definition = store.Get<TilesetDef>(source.TileSet)
			                 ?? throw new InvalidOperationException($"Tileset '{source.TileSet}' is not registered.");
			result.Add(new MapTileset(source.FirstGid, definition));
		}

		result.Sort(static (left, right) => left.FirstGid.CompareTo(right.FirstGid));

		for (var index = 1; index < result.Count; index++)
		{
			if (result[index - 1].FirstGid == result[index].FirstGid)
				throw new InvalidOperationException($"Map contains duplicate tileset first gid {result[index].FirstGid}.");
		}

		return [.. result];
	}

	private static TileRendererDef[] CollectRenderers(MapTileset[] tilesets, ContentStore store)
	{
		var renderers = new Dictionary<ContentKey, TileRendererDef>();

		foreach (var tileset in tilesets)
		{
			foreach (var tileData in tileset.TileDataValues)
			{
				if (!string.IsNullOrWhiteSpace(tileData.Renderer))
				{
					var renderer = store.Get<TileRendererDef>(tileData.Renderer, tileset.Definition)
					               ?? throw new InvalidOperationException($"Tile renderer '{tileData.Renderer}' is not registered.");

					renderers.TryAdd(renderer.Key, renderer);
				}

				if (tileData.AutoTile is { TaperRenderer: { Length: > 0 } taperRendererId } && !string.IsNullOrWhiteSpace(taperRendererId))
				{
					var taperRenderer = store.Get<TileRendererDef>(taperRendererId, tileset.Definition)
					                    ?? throw new InvalidOperationException($"Tile renderer '{taperRendererId}' is not registered.");

					renderers.TryAdd(taperRenderer.Key, taperRenderer);
				}
			}

			foreach (var transition in tileset.CompiledTransitions)
			{
				var rendererId = transition.Definition.Renderer;
				if (string.IsNullOrWhiteSpace(rendererId)) continue;

				var renderer = store.Get<TileRendererDef>(rendererId, tileset.Definition)
				               ?? throw new InvalidOperationException($"Tile renderer '{rendererId}' is not registered.");

				renderers.TryAdd(renderer.Key, renderer);
			}
		}

		var keys = new List<ContentKey>(renderers.Keys);
		keys.Sort();

		var result = new List<TileRendererDef>(keys.Count);

		foreach (var key in keys) result.Add(renderers[key]);

		return [.. result];
	}

	private static void ValidateTiles(ushort[,] tiles, MapTileset[] tilesets)
	{
		for (var y = 0; y < tiles.GetLength(1); y++)
		for (var x = 0; x < tiles.GetLength(0); x++)
		{
			var id = tiles[x, y];
			if (id == Map.EmptyGid || FindTilesetIndex(tilesets, id) >= 0) continue;

			throw new InvalidOperationException($"Tile ({x},{y}) has id {id}, but no matching tileset is registered.");
		}
	}

	private static TerrainDef?[] BuildTerrainGrid(
		ushort[,] tiles,
		int width,
		int height,
		MapTileset[] tilesets,
		ContentStore store)
	{
		var grid = new TerrainDef?[width * height];
		if (width == 0 || height == 0 || tilesets.Length == 0) return grid;

		var cache = new Dictionary<ushort, TerrainDef?>();
		for (var y = 0; y < height; y++)
		{
			var rowOffset = y * width;
			for (var x = 0; x < width; x++)
			{
				var id = tiles[x, y];
				if (id == Map.EmptyGid) continue;

				if (!cache.TryGetValue(id, out var terrain))
				{
					var index = FindTilesetIndex(tilesets, id);
					if (index >= 0)
					{
						var tileset = tilesets[index];
						var tileData = tileset.GetTileData(tileset.LocalId(id));
						terrain = store.Get<TerrainDef>(tileData.Terrain, tileset.Definition);
					}

					cache[id] = terrain;
				}

				grid[rowOffset + x] = terrain;
			}
		}

		return grid;
	}

	private static MapChunk[] BuildChunks(int width, int height, int chunkSize)
	{
		if (width <= 0 || height <= 0)
			return [];

		var chunks = new List<MapChunk>(
			(width + chunkSize - 1) / chunkSize * ((height + chunkSize - 1) / chunkSize));

		for (var tileY = 0; tileY < height; tileY += chunkSize)
		{
			var rows = Math.Min(chunkSize, height - tileY);

			for (var tileX = 0; tileX < width; tileX += chunkSize)
			{
				var columns = Math.Min(chunkSize, width - tileX);

				chunks.Add(new MapChunk(
					tileX,
					tileY,
					columns,
					rows,
					new RectangleF(
						tileX * (float)TileSize,
						tileY * (float)TileSize,
						columns * (float)TileSize,
						rows * (float)TileSize)));
			}
		}

		return [.. chunks];
	}

	private static int FindTilesetIndex(MapTileset[] tilesets, ushort id)
	{
		var low = 0;
		var high = tilesets.Length - 1;

		while (low <= high)
		{
			var middle = low + (high - low) / 2;

			if (tilesets[middle].FirstGid <= id)
				low = middle + 1;
			else
				high = middle - 1;
		}

		return high >= 0 && tilesets[high].Contains(id) ? high : -1;
	}
}

public readonly record struct MapChunk(int TileX, int TileY, int Columns, int Rows, RectangleF Bounds)
{
	public int TileCount => Columns * Rows;
	public Vector2 Position => new(TileX, TileY);
}

public readonly record struct MapTile(
	ushort Id,
	MapTileset? Tileset,
	int LocalId,
	int Column,
	int Row,
	RectangleF Uv,
	TerrainDef? Terrain,
	TileRendererDef? Renderer)
{
	public bool IsEmpty => Tileset is null;
	public bool HasTileset => Tileset is not null;
}

public readonly record struct MapTileOverlay(
	MapTileset Tileset,
	int LocalId,
	RectangleF Uv,
	TileRendererDef? Renderer,
	int Priority);

public sealed class MapTileset
{
	private static readonly FrozenSet<string> _emptyGroups = FrozenSet<string>.Empty;
	private readonly Dictionary<int, TileData> _tileData;
	private readonly FrozenDictionary<int, FrozenSet<string>> _autoTileConnectSets;
	private readonly FrozenDictionary<int, FrozenSet<string>> _autoTileTaperSets;

	public MapTileset(ushort firstGid, TilesetDef definition)
	{
		FirstGid = firstGid;
		Definition = definition;

		if (definition.Width <= 0 || definition.Height <= 0)
			throw new InvalidOperationException($"Tileset '{definition.Id}' must have a positive image size.");

		if (definition.TileWidth <= 0 || definition.TileHeight <= 0)
			throw new InvalidOperationException($"Tileset '{definition.Id}' must have a positive tile size.");

		if (definition.LeftMargin < 0 || definition.TopMargin < 0 ||
		    definition.RightMargin < 0 || definition.BottomMargin < 0)
			throw new InvalidOperationException($"Tileset '{definition.Id}' has a negative margin.");

		var strideX = definition.TileWidth + definition.HorizontalSpacing;
		var strideY = definition.TileHeight + definition.VerticalSpacing;

		if (strideX <= 0 || strideY <= 0)
			throw new InvalidOperationException($"Tileset '{definition.Id}' has an invalid spacing.");

		Columns = (definition.Width - definition.LeftMargin - definition.RightMargin + definition.HorizontalSpacing) / strideX;
		Rows = (definition.Height - definition.TopMargin - definition.BottomMargin + definition.VerticalSpacing) / strideY;

		if (Columns <= 0 || Rows <= 0)
			throw new InvalidOperationException($"Tileset '{definition.Id}' does not contain a complete tile.");

		_tileData = new Dictionary<int, TileData>(definition.TileData.Count);
		var connectSets = new Dictionary<int, FrozenSet<string>>();
		var taperSets = new Dictionary<int, FrozenSet<string>>();

		foreach (var pair in definition.TileData)
		{
			if (!int.TryParse(pair.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var localId) ||
			    localId < 0 || localId >= TileCount)
				continue;

			if (pair.Value.Random is { } variants)
				foreach (var variant in variants)
				{
					if ((uint)variant >= (uint)TileCount)
						throw new InvalidOperationException(
							$"Tileset '{definition.Id}' tile {localId} has random variant {variant}, " +
							$"but the tileset only contains {TileCount} tile(s).");
				}

			if (pair.Value.AutoTile is { Mode: not AutoTileMode.None } autoTile)
			{
				var requiredCount = autoTile.Mode == AutoTileMode.Cardinal16
					? AutoTileBitmask.CardinalTileCount
					: AutoTileBitmask.BlobTileCount;
				if (autoTile.BaseTile < 0 || autoTile.BaseTile + requiredCount > TileCount)
					throw new InvalidOperationException(
						$"Tileset '{definition.Id}' tile {localId} autoTile range [{autoTile.BaseTile}, {autoTile.BaseTile + requiredCount - 1}] " +
						$"is outside the tileset (tile count {TileCount}).");

				if (autoTile.InteriorRandom is { } interior)
					foreach (var variant in interior)
					{
						if ((uint)variant >= (uint)TileCount)
							throw new InvalidOperationException(
								$"Tileset '{definition.Id}' tile {localId} has autoTile interior variant {variant}, " +
								$"but the tileset only contains {TileCount} tile(s).");
					}

				if (autoTile.ConnectTo is { Length: > 0 } configured)
				{
					connectSets[localId] = configured.ToFrozenSet(StringComparer.Ordinal);
				}
				else if (!string.IsNullOrEmpty(pair.Value.Group))
				{
					connectSets[localId] = new[] { pair.Value.Group }.ToFrozenSet(StringComparer.Ordinal);
				}
				else
				{
					connectSets[localId] = _emptyGroups;
				}

				if (autoTile.TaperBaseTile >= 0)
				{
					if (autoTile.TaperBaseTile + AutoTileBitmask.TaperTileCount > TileCount)
						throw new InvalidOperationException(
							$"Tileset '{definition.Id}' tile {localId} autoTile taper range [{autoTile.TaperBaseTile}, {autoTile.TaperBaseTile + AutoTileBitmask.TaperTileCount - 1}] " +
							$"is outside the tileset (tile count {TileCount}).");

					if (autoTile.TaperOnGroups is { Length: > 0 } taperConfigured)
						taperSets[localId] = taperConfigured.ToFrozenSet(StringComparer.Ordinal);
				}
			}

			_tileData[localId] = pair.Value;
		}

		_autoTileConnectSets = connectSets.ToFrozenDictionary();
		_autoTileTaperSets = taperSets.ToFrozenDictionary();

		if (definition.Transitions is { Count: > 0 } transitions)
		{
			var compiled = new List<CompiledTransitionRule>(transitions.Count);
			for (var i = 0; i < transitions.Count; i++)
			{
				var transition = transitions[i];
				if (transition.BaseTile < 0 || transition.BaseTile + AutoTileBitmask.TransitionTileCount > TileCount)
					throw new InvalidOperationException(
						$"Tileset '{definition.Id}' transition {i} range [{transition.BaseTile}, {transition.BaseTile + AutoTileBitmask.TransitionTileCount - 1}] " +
						$"is outside the tileset (tile count {TileCount}).");

				var sourceList = new List<string>();
				if (transition.SourceGroups is { Length: > 0 })
				{
					foreach (var source in transition.SourceGroups)
						if (!string.IsNullOrEmpty(source))
							sourceList.Add(source);
				}
				else if (!string.IsNullOrEmpty(transition.SourceGroup))
				{
					sourceList.Add(transition.SourceGroup);
				}

				var targetList = new List<string>();
				if (transition.TargetGroups is { Length: > 0 })
				{
					foreach (var target in transition.TargetGroups)
						if (!string.IsNullOrEmpty(target))
							targetList.Add(target);
				}

				if (sourceList.Count == 0 || targetList.Count == 0)
					continue;

				compiled.Add(new CompiledTransitionRule(
					transition,
					sourceList.ToFrozenSet(StringComparer.Ordinal),
					targetList.ToFrozenSet(StringComparer.Ordinal),
					i));
			}

			compiled.Sort(static (left, right) =>
			{
				var byPriority = left.Definition.Priority.CompareTo(right.Definition.Priority);
				return byPriority != 0 ? byPriority : left.Order.CompareTo(right.Order);
			});

			CompiledTransitions = [.. compiled];
		}
		else
		{
			CompiledTransitions = [];
		}
	}

	public ushort FirstGid { get; }
	public TilesetDef Definition { get; }
	public int Columns { get; }
	public int Rows { get; }
	public int TileWidth => Definition.TileWidth;
	public int TileHeight => Definition.TileHeight;
	public int TileCount => Columns * Rows;
	public IEnumerable<TileData> TileDataValues => _tileData.Values;
	public CompiledTransitionRule[] CompiledTransitions { get; }

	public UPath TextureKey => Definition.ResolveResourcePath(Definition.Texture);

	public bool Contains(ushort id)
		=> id != Map.EmptyGid && id >= FirstGid && id - FirstGid < TileCount;

	public int LocalId(ushort id) => id - FirstGid;

	public TileData GetTileData(int localId) => _tileData.GetValueOrDefault(localId);

	public string GetGroup(int localId) => _tileData.TryGetValue(localId, out var data) ? data.Group : "";

	public FrozenSet<string> GetAutoTileConnectSet(int localId)
		=> _autoTileConnectSets.GetValueOrDefault(localId, _emptyGroups);

	public FrozenSet<string> GetAutoTileTaperSet(int localId)
		=> _autoTileTaperSets.GetValueOrDefault(localId, _emptyGroups);

	public RectangleF GetUv(int localId)
	{
		if ((uint)localId >= (uint)TileCount)
			throw new ArgumentOutOfRangeException(nameof(localId), localId, "Tile local id is outside the tileset.");

		var column = localId % Columns;
		var row = localId / Columns;
		var left = Definition.LeftMargin + column * (TileWidth + Definition.HorizontalSpacing);
		var top = Definition.TopMargin + row * (TileHeight + Definition.VerticalSpacing);

		return new RectangleF(
			left / (float)Definition.Width,
			top / (float)Definition.Height,
			TileWidth / (float)Definition.Width,
			TileHeight / (float)Definition.Height);
	}
}
