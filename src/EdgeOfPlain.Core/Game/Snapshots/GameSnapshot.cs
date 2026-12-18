using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Arch.Core;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Resources;
using EdgeOfPlain.Core.Game.Triggers;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using Tomlyn;

namespace EdgeOfPlain.Core.Game.Snapshots;

public sealed class GameSnapshot
{
	private const int FormatVersion = 8;
	private readonly WorldState[] _worlds;
	private readonly PlayerEntry[] _players;

	private GameSnapshot(WorldState[] worlds, PlayerEntry[] players)
	{
		_worlds = worlds;
		_players = players;
	}

	public static Task<byte[]> CaptureAsync(GameCore core, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(core);
		if (!core.IsPaused) throw new InvalidOperationException("Pause the game before capturing a snapshot.");
		cancellationToken.ThrowIfCancellationRequested();
		if (core.Commands.PendingCount != 0)
			throw new InvalidOperationException("Apply queued commands before synchronization.");
		if (core.Resources.HasPendingChanges)
			throw new InvalidOperationException("Apply queued resource changes before synchronization.");
		var worlds = core.Worlds.Select(CaptureWorld).ToArray();
		var players = core.Players.Entries
			.OrderBy(pair => pair.Key)
			.Select(pair => new PlayerEntry(pair.Key, pair.Value.Serialize()))
			.ToArray();
		var snapshot = new GameSnapshot(worlds, players);
		return Task.Run(() => snapshot.Encode(cancellationToken), cancellationToken);
	}

	public static Task<GameSnapshot> DecodeAsync(byte[] bytes, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(bytes);
		return Task.Run(() => Decode(bytes, cancellationToken), cancellationToken);
	}

	public void Apply(GameCore core)
	{
		ArgumentNullException.ThrowIfNull(core);
		if (!core.IsPaused) throw new InvalidOperationException("Pause the game before applying a snapshot.");
		if (core.Resources.HasPendingChanges)
			throw new InvalidOperationException("Apply queued resource changes before applying a snapshot.");
		var types = ComponentRegistry.TypeToComponentType.Keys.ToDictionary(ComponentSnapshotCodec.Signature);
		var prepared = new List<GameWorld>();
		try
		{
			foreach (var state in _worlds)
			{
				var world = new GameWorld(GameMap.Build(state.Map, state.ChunkSize), new WorldKey(state.Key),
					core.Resources);
				prepared.Add(world);
				var entities = new Entity[state.Entities.Length];
				var units = new Dictionary<UnitId, Entity>();
				for (var i = entities.Length - 1; i >= 0; i--)
				{
					var saved = state.Entities[i];
					var components = new object[saved.Components.Length];
					var signature = new ComponentType[components.Length];
					var seen = new HashSet<Type>();
					for (var j = 0; j < components.Length; j++)
					{
						var component = saved.Components[j];
						if (!types.TryGetValue(component.Type, out var type) || !seen.Add(type))
							throw new InvalidDataException($"Unknown or duplicate component '{component.Type}'.");
						components[j] = ComponentSnapshotCodec.For(type).Decode(component.Bytes);
						signature[j] = ComponentRegistry.TypeToComponentType[type];
					}
					var entity = world.World.Create(new Signature(signature));
					entities[i] = entity;
					foreach (var component in components) world.World.Set(entity, component);
					if (saved.UnitId != UnitId.None)
					{
						if (saved.UnitId < 1 || saved.UnitId > state.LastUnitId ||
						    !units.TryAdd(new UnitId(saved.UnitId), entity))
							throw new InvalidDataException("Invalid unit identity.");
					}
				}
				world.Units.Restore(units, state.LastUnitId);
				world.Resources.Restore(state.Resources.Select(entry =>
					(entry.PlayerId, entry.ResourceId, entry.Amount)));
				world.Resources.RestoreStorageLimits(state.StorageLimits.Select(entry =>
					(entry.PlayerId, entry.ResourceId, entry.Limit)));
				foreach (var path in state.Paths)
				{
					RequireEntity(path.Entity, entities.Length);
					if (path.Index < 0 || path.Index > path.Points.Length || path.Attempts < 0)
						throw new InvalidDataException("Invalid path state.");
					var handle = new EntityHandle(entities[path.Entity]);
					if (world.Pathfinding.HasPath(handle)) throw new InvalidDataException("Duplicate entity path.");
					world.Pathfinding.SetPath(handle, [.. path.Points], path.Target);
					var restored = world.Pathfinding.Paths[handle];
					restored.Index = path.Index;
					restored.RepathAttempts = path.Attempts;
				}
				var occupied = new Dictionary<EntityHandle, long[]>();
				foreach (var building in state.Occupancy)
				{
					RequireEntity(building.Entity, entities.Length);
					if (!occupied.TryAdd(new EntityHandle(entities[building.Entity]), building.Tiles))
						throw new InvalidDataException("Duplicate occupied entity.");
				}
				world.Pathfinding.Occupancy.Restore(occupied, state.OccupancyVersion);
				world.RestoreSimulationState(state.Tick, state.Triggers);
			}
			core.ReplaceWorlds(prepared);
			core.Players.Restore(_players.Select(player =>
				new KeyValuePair<int, PlayerData>(player.PlayerId, PlayerData.Deserialize(player.Data))));
			prepared.Clear();
		}
		finally
		{
			foreach (var world in prepared) world.Dispose();
		}
	}

	private static WorldState CaptureWorld(GameWorld world)
	{
		if (world.Commands.PendingCount != 0) throw new InvalidOperationException("Apply queued commands before synchronization.");
		if (world.Resources.HasPendingChanges)
			throw new InvalidOperationException("Apply queued resource changes before synchronization.");
		var description = new QueryDescription();
		var entities = new Entity[world.World.CountEntities(in description)];
		world.World.GetEntities(in description, entities);
		var indices = new Dictionary<EntityHandle, int>();
		var saved = new EntityState[entities.Length];
		for (var i = 0; i < entities.Length; i++)
		{
			indices.Add(new EntityHandle(entities[i]), i);
			world.Units.TryGet(entities[i], out var id);
			var components = world.World.GetAllComponents(entities[i])
				.Select(component => component ?? throw new InvalidDataException("Null snapshot component."))
				.Select(component =>
					new ComponentState(ComponentSnapshotCodec.Signature(component.GetType()),
						ComponentSnapshotCodec.For(component.GetType()).Encode(component))).ToArray();
			saved[i] = new EntityState(id.Value, components);
		}
		var resources = world.Resources.ExportResources()
			.Select(entry => new ResourceState(entry.PlayerId, entry.ResourceId, entry.Amount.m_rawValue)).ToArray();
		var storageLimits = world.Resources.ExportStorageLimits()
			.Select(entry => new StorageLimitState(entry.PlayerId, entry.ResourceId, entry.Limit.m_rawValue)).ToArray();
		var paths = world.Pathfinding.Paths.Select(pair =>
			new PathState(indices[pair.Key], pair.Value.TargetTile, pair.Value.Index,
				pair.Value.RepathAttempts, pair.Value.Waypoints.ToArray())).ToArray();
		var occupancy = world.Pathfinding.Occupancy.Buildings.Select(pair =>
			new OccupancyState(indices[pair.Key], pair.Value.ToArray())).ToArray();
		return new WorldState(world.Key.Value, world.Map.Export(), world.Map.ChunkSize, world.Units.LastIssuedId,
			world.Pathfinding.Occupancy.Version, world.Tick, world.Triggers.CaptureState(), saved, resources,
			storageLimits, paths, occupancy);
	}

	public static byte[] ComputeStateHash(GameCore core)
	{
		ArgumentNullException.ThrowIfNull(core);
		var worlds = core.Worlds.Select(CaptureWorld).ToArray();
		var players = core.Players.Entries
			.OrderBy(pair => pair.Key)
			.Select(pair => new PlayerEntry(pair.Key, pair.Value.Serialize()))
			.ToArray();
		using var output = new MemoryStream();
		using (var writer = new BinaryWriter(output, Encoding.UTF8, true))
			WriteCanonical(writer, worlds, players, CancellationToken.None);
		return SHA256.HashData(output.ToArray());
	}

	private static void WriteCanonical(BinaryWriter writer, WorldState[] worlds, PlayerEntry[] players,
		CancellationToken cancellationToken)
	{
		writer.Write(FormatVersion);
		writer.Write(worlds.Length);
		foreach (var world in worlds)
		{
			cancellationToken.ThrowIfCancellationRequested();
			writer.Write(world.Key);
			writer.Write(TomlSerializer.Serialize(world.Map, TomlynUtils.Options));
			writer.Write(world.ChunkSize);
			writer.Write(world.LastUnitId);
			writer.Write(world.OccupancyVersion);
			writer.Write(world.Tick);
			WriteTriggerState(writer, world.Triggers);
			writer.Write(world.Entities.Length);
			foreach (var entity in world.Entities)
			{
				cancellationToken.ThrowIfCancellationRequested();
				writer.Write(entity.UnitId);
				writer.Write(entity.Components.Length);
				foreach (var component in entity.Components)
				{
					writer.Write(component.Type);
					writer.Write(component.Bytes.Length);
					writer.Write(component.Bytes);
				}
			}
			writer.Write(world.Resources.Length);
			foreach (var resource in world.Resources)
			{
				writer.Write(resource.PlayerId);
				writer.Write(resource.ResourceId);
				writer.Write(resource.Amount);
			}
			writer.Write(world.StorageLimits.Length);
			foreach (var storageLimit in world.StorageLimits)
			{
				writer.Write(storageLimit.PlayerId);
				writer.Write(storageLimit.ResourceId);
				writer.Write(storageLimit.Limit);
			}
			writer.Write(world.Paths.Length);
			foreach (var path in world.Paths)
			{
				writer.Write(path.Entity);
				writer.Write(path.Target);
				writer.Write(path.Index);
				writer.Write(path.Attempts);
				writer.Write(path.Points.Length);
				foreach (var point in path.Points)
				{
					writer.Write(long.Parse(point.X.m_rawValue.ToString(CultureInfo.InvariantCulture),
						CultureInfo.InvariantCulture));
					writer.Write(long.Parse(point.Y.m_rawValue.ToString(CultureInfo.InvariantCulture),
						CultureInfo.InvariantCulture));
				}
			}
			writer.Write(world.Occupancy.Length);
			foreach (var building in world.Occupancy)
			{
				writer.Write(building.Entity);
				writer.Write(building.Tiles.Length);
				foreach (var tile in building.Tiles) writer.Write(tile);
			}
		}

		writer.Write(players.Length);
		foreach (var player in players)
		{
			writer.Write(player.PlayerId);
			writer.Write(player.Data.Length);
			writer.Write(player.Data);
		}
	}

	private byte[] Encode(CancellationToken cancellationToken)
	{
		using var output = new MemoryStream();
		using (var compressed = new DeflateStream(output, CompressionLevel.Fastest, true))
		using (var writer = new BinaryWriter(compressed, Encoding.UTF8, true))
			WriteCanonical(writer, _worlds, _players, cancellationToken);
		return output.ToArray();
	}

	private static GameSnapshot Decode(byte[] bytes, CancellationToken cancellationToken)
	{
		using var input = new MemoryStream(bytes, false);
		using var deflate = new DeflateStream(input, CompressionMode.Decompress);
		using var expanded = new MemoryStream();
		var buffer = new byte[81920];
		int read;
		while ((read = deflate.Read(buffer)) != 0)
		{
			cancellationToken.ThrowIfCancellationRequested();
			expanded.Write(buffer, 0, read);
		}
		expanded.Position = 0;
		using var reader = new BinaryReader(expanded, Encoding.UTF8, true);
		if (reader.ReadInt32() != FormatVersion) throw new InvalidDataException("Unknown snapshot version.");
		var worlds = new WorldState[ReadCount(reader, sizeof(int))];
		var keys = new HashSet<int>();
		for (var i = 0; i < worlds.Length; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var key = reader.ReadInt32();
			if (key <= 0 || !keys.Add(key)) throw new InvalidDataException("Invalid world key.");
			var map = TomlSerializer.Deserialize<Map>(reader.ReadString(), TomlynUtils.Options);
			var chunkSize = reader.ReadInt32();
			var lastUnitId = reader.ReadInt32();
			var occupancyVersion = reader.ReadInt32();
			if (chunkSize <= 0 || lastUnitId < 0) throw new InvalidDataException("Invalid world state.");
			var tick = reader.ReadInt64();
			if (tick < 0) throw new InvalidDataException("Invalid world tick.");
			var triggers = ReadTriggerState(reader);
			var entities = new EntityState[ReadCount(reader, 2 * sizeof(int))];
			for (var j = 0; j < entities.Length; j++)
			{
				cancellationToken.ThrowIfCancellationRequested();
				var unitId = reader.ReadInt32();
				var components = new ComponentState[ReadCount(reader, sizeof(int) + sizeof(byte))];
				for (var k = 0; k < components.Length; k++)
				{
					var type = reader.ReadString();
					var data = reader.ReadBytes(ReadCount(reader, sizeof(byte)));
					components[k] = new ComponentState(type, data);
				}
				entities[j] = new EntityState(unitId, components);
			}
			var resources = new ResourceState[ReadCount(reader, sizeof(int) + 1 + sizeof(long))];
			var seenResources = new HashSet<(int, string)>();
			for (var j = 0; j < resources.Length; j++)
			{
				cancellationToken.ThrowIfCancellationRequested();
				var playerId = reader.ReadInt32();
				var resourceId = reader.ReadString();
				var amount = reader.ReadInt64();
				if (playerId < PlayerTable.Neutral || string.IsNullOrWhiteSpace(resourceId) ||
				    !seenResources.Add((playerId, resourceId)))
					throw new InvalidDataException("Invalid world resource state.");
				resources[j] = new ResourceState(playerId, resourceId, amount);
			}
			var storageLimits = new StorageLimitState[ReadCount(reader, sizeof(int) + 1 + sizeof(long))];
			var seenStorageLimits = new HashSet<(int, string)>();
			for (var j = 0; j < storageLimits.Length; j++)
			{
				cancellationToken.ThrowIfCancellationRequested();
				var playerId = reader.ReadInt32();
				var resourceId = reader.ReadString();
				var limit = reader.ReadInt64();
				if (playerId < PlayerTable.Neutral || string.IsNullOrWhiteSpace(resourceId) ||
				    !seenStorageLimits.Add((playerId, resourceId)) ||
				    Fixed64.FromRaw(limit) < ResourceDef.UnlimitedStorageLimit)
					throw new InvalidDataException("Invalid world storage limit state.");
				storageLimits[j] = new StorageLimitState(playerId, resourceId, limit);
			}
			var paths = new PathState[ReadCount(reader, 4 * sizeof(int) + sizeof(long))];
			for (var j = 0; j < paths.Length; j++)
			{
				var entity = reader.ReadInt32();
				var target = reader.ReadInt64();
				var index = reader.ReadInt32();
				var attempts = reader.ReadInt32();
				var points = new Vector2d[ReadCount(reader, 2 * sizeof(long))];
				for (var k = 0; k < points.Length; k++)
					points[k] = new Vector2d(Fixed64.FromRaw(reader.ReadInt64()), Fixed64.FromRaw(reader.ReadInt64()));
				paths[j] = new PathState(entity, target, index, attempts, points);
			}
			var buildings = new OccupancyState[ReadCount(reader, 2 * sizeof(int))];
			for (var j = 0; j < buildings.Length; j++)
			{
				var entity = reader.ReadInt32();
				var tiles = new long[ReadCount(reader, sizeof(long))];
				for (var k = 0; k < tiles.Length; k++) tiles[k] = reader.ReadInt64();
				buildings[j] = new OccupancyState(entity, tiles);
			}
			worlds[i] = new WorldState(key, map, chunkSize, lastUnitId, occupancyVersion, tick, triggers,
				entities, resources, storageLimits, paths, buildings);
		}
		var players = new PlayerEntry[ReadCount(reader, 2 * sizeof(int))];
		var previousPlayerId = int.MinValue;
		for (var i = 0; i < players.Length; i++)
		{
			var playerId = reader.ReadInt32();
			var length = reader.ReadInt32();
			if (playerId < -1 || playerId <= previousPlayerId || length < 0 ||
			    length > reader.BaseStream.Length - reader.BaseStream.Position)
				throw new InvalidDataException("Invalid player snapshot.");
			var data = reader.ReadBytes(length);
			if (data.Length != length) throw new InvalidDataException("Invalid player snapshot.");
			PlayerData.Deserialize(data);
			previousPlayerId = playerId;
			players[i] = new PlayerEntry(playerId, data);
		}
		if (expanded.Position != expanded.Length)
			throw new InvalidDataException("Invalid snapshot contents.");
		return new GameSnapshot(worlds, players);
	}

	private static int ReadCount(BinaryReader reader, int minimumBytes)
	{
		var count = reader.ReadInt32();
		if (count < 0 || count > (reader.BaseStream.Length - reader.BaseStream.Position) / minimumBytes)
			throw new InvalidDataException("Invalid snapshot length.");
		return count;
	}

	private static void WriteTriggerState(BinaryWriter writer, TriggerRuntimeState state)
	{
		writer.Write(state.Enabled.Length);
		foreach (var enabled in state.Enabled) writer.Write(enabled);
		writer.Write(state.FiredCounts.Length);
		foreach (var firedCount in state.FiredCounts) writer.Write(firedCount);
		writer.Write(state.Variables.Length);
		foreach (var variable in state.Variables)
		{
			writer.Write((byte)variable.Type);
			switch (variable.Type)
			{
				case TriggerVariableType.Bool:
					writer.Write(variable.BoolValue);
					break;
				case TriggerVariableType.Integer:
					writer.Write(variable.IntValue);
					break;
				default:
					throw new InvalidDataException("Invalid trigger variable state.");
			}
		}
	}

	private static TriggerRuntimeState ReadTriggerState(BinaryReader reader)
	{
		var enabled = new bool[ReadCount(reader, sizeof(bool))];
		for (var i = 0; i < enabled.Length; i++)
		{
			var value = reader.ReadByte();
			if (value > 1) throw new InvalidDataException("Invalid trigger enabled state.");
			enabled[i] = value != 0;
		}

		var firedCounts = new long[ReadCount(reader, sizeof(long))];
		for (var i = 0; i < firedCounts.Length; i++)
		{
			firedCounts[i] = reader.ReadInt64();
			if (firedCounts[i] < 0) throw new InvalidDataException("Invalid trigger fired count.");
		}

		var variables = new TriggerValue[ReadCount(reader, sizeof(byte) + sizeof(bool))];
		for (var i = 0; i < variables.Length; i++)
		{
			var rawType = reader.ReadByte();
			variables[i] = rawType switch
			{
				0 => TriggerValue.FromBool(reader.ReadBoolean()),
				1 => TriggerValue.FromInt(reader.ReadInt64()),
				_ => throw new InvalidDataException("Invalid trigger variable state."),
			};
		}

		return new TriggerRuntimeState(enabled, firedCounts, variables);
	}

	private static void RequireEntity(int index, int count)
	{
		if ((uint)index >= (uint)count) throw new InvalidDataException("Invalid entity reference.");
	}

	private sealed record ComponentState(string Type, byte[] Bytes);
	private sealed record EntityState(int UnitId, ComponentState[] Components);
	private sealed record ResourceState(int PlayerId, string ResourceId, long Amount);
	private sealed record StorageLimitState(int PlayerId, string ResourceId, long Limit);
	private sealed record PathState(int Entity, long Target, int Index, int Attempts, Vector2d[] Points);
	private sealed record OccupancyState(int Entity, long[] Tiles);
	private sealed record PlayerEntry(int PlayerId, byte[] Data);
	private sealed record WorldState(int Key, Map Map, int ChunkSize, int LastUnitId, int OccupancyVersion,
		long Tick, TriggerRuntimeState Triggers,
		EntityState[] Entities, ResourceState[] Resources, StorageLimitState[] StorageLimits, PathState[] Paths,
		OccupancyState[] Occupancy);
}
