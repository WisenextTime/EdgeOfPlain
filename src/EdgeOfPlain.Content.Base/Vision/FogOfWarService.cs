using System;
using System.Collections.Generic;
using System.IO;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Vision;

public enum FogVisibility : byte
{
	Unexplored = 0,
	Explored = 1,
	Visible = 2,
}

public sealed class FogOfWarService
{
	public static readonly Fixed64 DefaultVisionRange = (Fixed64)224;

	private const int HalfTile = GameMap.TileSize / 2;

	private static readonly QueryDescription _visionQuery =
		new QueryDescription().WithAll<TransformComponent, HealthComponent, OwnerComponent>();

	private readonly Dictionary<int, byte[]> _grids = [];
	private readonly List<int> _sortedGroups = [];

	public FogOfWarService(GameWorld world)
	{
		ArgumentNullException.ThrowIfNull(world);
		Width = world.Map.Width;
		Height = world.Map.Height;
		Enabled = world.Rules.FogOfWarEnabled;
	}

	public int Width { get; private set; }

	public int Height { get; private set; }

	public bool Enabled { get; private set; }

	public int Version { get; private set; }

	public static FogOfWarService GetOrCreate(GameWorld world)
	{
		ArgumentNullException.ThrowIfNull(world);
		return world.GetOrAddService(static w => new FogOfWarService(w));
	}

	public static int ResolveViewerGroup(PlayerTable players, int playerId)
	{
		ArgumentNullException.ThrowIfNull(players);
		if (playerId < 0) return PlayerTable.Neutral;
		if (players.TryGetTeam(playerId, out var team) && team >= 0) return team;
		return -2 - playerId;
	}

	public void SetEnabled(GameWorld world, bool enabled)
	{
		ArgumentNullException.ThrowIfNull(world);
		if (Enabled == enabled) return;

		Enabled = enabled;
		Version++;
		if (enabled)
			Refresh(world);
	}

	public void Refresh(GameWorld world)
	{
		ArgumentNullException.ThrowIfNull(world);
		if (!Enabled) return;

		EnsureDimensions(world.Map);
		if (Width <= 0 || Height <= 0) return;

		foreach (var grid in _grids.Values)
		{
			var span = grid.AsSpan();
			for (var i = 0; i < span.Length; i++)
			{
				if (span[i] == (byte)FogVisibility.Visible)
					span[i] = (byte)FogVisibility.Explored;
			}
		}

		var forEach = new StampVisionForEach(this, world.Players);
		world.World.InlineEntityQuery<StampVisionForEach, TransformComponent, HealthComponent, OwnerComponent>(
			in _visionQuery, ref forEach);

		Version++;
	}

	public void RevealEntity(GameWorld world, Entity entity)
	{
		ArgumentNullException.ThrowIfNull(world);
		if (!Enabled || !entity.IsAlive()) return;
		if (!entity.TryGet<TransformComponent>(out var transform) ||
		    !entity.TryGet<HealthComponent>(out var health) ||
		    !entity.TryGet<OwnerComponent>(out var owner))
			return;
		if (health.Health <= 0 || owner.PlayerId < 0) return;

		EnsureDimensions(world.Map);
		if (Width <= 0 || Height <= 0) return;

		var range = entity.TryGet<VisionComponent>(out var vision) ? vision.Range : DefaultVisionRange;
		if (range <= Fixed64.Zero) return;

		var group = ResolveViewerGroup(world.Players, owner.PlayerId);
		StampCircle(GetOrCreateGrid(group), transform.Position, range);
		Version++;
	}

	public ReadOnlySpan<byte> GetVisibilityGrid(PlayerTable players, int viewerPlayerId)
	{
		ArgumentNullException.ThrowIfNull(players);
		var group = ResolveViewerGroup(players, viewerPlayerId);
		return _grids.TryGetValue(group, out var grid) ? grid : ReadOnlySpan<byte>.Empty;
	}

	public FogVisibility GetTileVisibility(PlayerTable players, int viewerPlayerId, int tileX, int tileY)
	{
		if (!Enabled) return FogVisibility.Visible;
		if ((uint)tileX >= (uint)Width || (uint)tileY >= (uint)Height)
			return FogVisibility.Unexplored;

		var group = ResolveViewerGroup(players, viewerPlayerId);
		if (!_grids.TryGetValue(group, out var grid))
			return FogVisibility.Unexplored;

		return (FogVisibility)grid[tileY * Width + tileX];
	}

	public bool IsPositionVisible(PlayerTable players, int viewerPlayerId, Vector2d worldPosition)
	{
		if (!Enabled) return true;
		var tileX = (int)FixedMath.Floor(worldPosition.X / (Fixed64)GameMap.TileSize);
		var tileY = (int)FixedMath.Floor(worldPosition.Y / (Fixed64)GameMap.TileSize);
		return GetTileVisibility(players, viewerPlayerId, tileX, tileY) == FogVisibility.Visible;
	}

	public bool IsUnitVisibleTo(GameWorld world, int viewerPlayerId, Entity targetEntity)
	{
		ArgumentNullException.ThrowIfNull(world);
		if (!Enabled || viewerPlayerId < 0) return true;
		if (!targetEntity.IsAlive() || !targetEntity.TryGet<TransformComponent>(out var transform))
			return false;
		if (targetEntity.TryGet<OwnerComponent>(out var owner) &&
		    world.Players.AreAllies(viewerPlayerId, owner.PlayerId))
			return true;

		var group = ResolveViewerGroup(world.Players, viewerPlayerId);
		if (!_grids.TryGetValue(group, out var grid))
			return false;

		var radius = targetEntity.TryGet<CollisionComponent>(out var collision) && collision.Radius > 0
			? collision.Radius
			: 0;

		if (radius < GameMap.TileSize)
		{
			var tileX = (int)FixedMath.Floor(transform.Position.X / (Fixed64)GameMap.TileSize);
			var tileY = (int)FixedMath.Floor(transform.Position.Y / (Fixed64)GameMap.TileSize);
			return (uint)tileX < (uint)Width &&
			       (uint)tileY < (uint)Height &&
			       grid[tileY * Width + tileX] == (byte)FogVisibility.Visible;
		}

		var r = (Fixed64)radius;
		var minX = Math.Max(0, (int)FixedMath.Floor((transform.Position.X - r) / (Fixed64)GameMap.TileSize));
		var maxX = Math.Min(Width - 1, (int)FixedMath.Floor((transform.Position.X + r) / (Fixed64)GameMap.TileSize));
		var minY = Math.Max(0, (int)FixedMath.Floor((transform.Position.Y - r) / (Fixed64)GameMap.TileSize));
		var maxY = Math.Min(Height - 1, (int)FixedMath.Floor((transform.Position.Y + r) / (Fixed64)GameMap.TileSize));

		for (var ty = minY; ty <= maxY; ty++)
		{
			var rowOffset = ty * Width;
			for (var tx = minX; tx <= maxX; tx++)
			{
				if (grid[rowOffset + tx] == (byte)FogVisibility.Visible)
					return true;
			}
		}

		return false;
	}

	public void WriteSnapshot(BinaryWriter writer)
	{
		ArgumentNullException.ThrowIfNull(writer);
		writer.Write(Enabled);
		writer.Write(Width);
		writer.Write(Height);

		_sortedGroups.Clear();
		foreach (var key in _grids.Keys)
			_sortedGroups.Add(key);
		_sortedGroups.Sort();

		writer.Write(_sortedGroups.Count);
		var expectedLength = Width * Height;
		for (var i = 0; i < _sortedGroups.Count; i++)
		{
			var group = _sortedGroups[i];
			var grid = _grids[group];
			if (grid.Length != expectedLength)
				throw new InvalidDataException($"Fog grid for group {group} has unexpected length {grid.Length}.");
			writer.Write(group);
			writer.Write(grid);
		}
	}

	public void ReadSnapshot(BinaryReader reader, GameWorld world)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(world);

		var enabled = reader.ReadBoolean();
		var width = reader.ReadInt32();
		var height = reader.ReadInt32();
		if (width != world.Map.Width || height != world.Map.Height || width < 0 || height < 0)
			throw new InvalidDataException("Fog of war snapshot dimensions do not match map.");

		var expectedLength = checked(width * height);
		var groupCount = reader.ReadInt32();
		if (groupCount < 0)
			throw new InvalidDataException("Invalid fog of war group count.");

		if (expectedLength > 0 && groupCount > (reader.BaseStream.Length - reader.BaseStream.Position) / expectedLength)
			throw new InvalidDataException("Truncated fog of war snapshot.");

		Enabled = enabled;
		Width = width;
		Height = height;
		_grids.Clear();

		var previousGroup = int.MinValue;
		for (var i = 0; i < groupCount; i++)
		{
			var group = reader.ReadInt32();
			if (i > 0 && group <= previousGroup)
				throw new InvalidDataException("Fog of war snapshot groups are not strictly ordered.");
			previousGroup = group;

			var grid = reader.ReadBytes(expectedLength);
			if (grid.Length != expectedLength)
				throw new InvalidDataException("Truncated fog of war grid data.");

			for (var j = 0; j < grid.Length; j++)
			{
				if (grid[j] > (byte)FogVisibility.Visible)
					throw new InvalidDataException($"Invalid fog visibility byte: {grid[j]}.");
			}

			_grids[group] = grid;
		}

		Version++;
	}

	private void EnsureDimensions(GameMap map)
	{
		if (Width == map.Width && Height == map.Height) return;
		Width = map.Width;
		Height = map.Height;
		_grids.Clear();
	}

	private byte[] GetOrCreateGrid(int group)
	{
		if (!_grids.TryGetValue(group, out var grid))
		{
			grid = new byte[Width * Height];
			_grids.Add(group, grid);
		}

		return grid;
	}

	private void StampCircle(byte[] grid, Vector2d center, Fixed64 range)
	{
		var effective = range + (Fixed64)HalfTile;
		var maxDistSq = (Int128)effective.m_rawValue * effective.m_rawValue;
		var tileSizeFx = (Fixed64)GameMap.TileSize;

		var minX = Math.Max(0, (int)FixedMath.Floor((center.X - effective) / tileSizeFx));
		var maxX = Math.Min(Width - 1, (int)FixedMath.Floor((center.X + effective) / tileSizeFx));
		var minY = Math.Max(0, (int)FixedMath.Floor((center.Y - effective) / tileSizeFx));
		var maxY = Math.Min(Height - 1, (int)FixedMath.Floor((center.Y + effective) / tileSizeFx));

		for (var ty = minY; ty <= maxY; ty++)
		{
			var tileCenterYRaw = ((Fixed64)(ty * GameMap.TileSize + HalfTile)).m_rawValue;
			var dy = (Int128)tileCenterYRaw - center.Y.m_rawValue;
			var dySq = dy * dy;
			var rowOffset = ty * Width;

			for (var tx = minX; tx <= maxX; tx++)
			{
				if (grid[rowOffset + tx] == (byte)FogVisibility.Visible) continue;

				var tileCenterXRaw = ((Fixed64)(tx * GameMap.TileSize + HalfTile)).m_rawValue;
				var dx = (Int128)tileCenterXRaw - center.X.m_rawValue;
				if (dx * dx + dySq <= maxDistSq)
					grid[rowOffset + tx] = (byte)FogVisibility.Visible;
			}
		}
	}

	private struct StampVisionForEach(FogOfWarService service, PlayerTable players)
		: IForEachWithEntity<TransformComponent, HealthComponent, OwnerComponent>
	{
		public void Update(Entity entity, ref TransformComponent transform, ref HealthComponent health, ref OwnerComponent owner)
		{
			if (health.Health <= 0 || owner.PlayerId < 0) return;

			var range = entity.TryGet<VisionComponent>(out var vision)
				? vision.Range
				: DefaultVisionRange;
			if (range <= Fixed64.Zero) return;

			var group = ResolveViewerGroup(players, owner.PlayerId);
			service.StampCircle(service.GetOrCreateGrid(group), transform.Position, range);
		}
	}
}
