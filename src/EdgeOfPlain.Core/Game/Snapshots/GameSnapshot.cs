using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Arch.Core;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Snapshots;

public sealed class GameSnapshot
{
	public const int DefaultMaxExpandedBytes = 64 * 1024 * 1024;
	private const int FormatVersion = 4;
	private readonly WorldState[] _worlds;
	private readonly PlayerEntry[] _players;
	private readonly byte _rulesFlags;

	private GameSnapshot(WorldState[] worlds, PlayerEntry[] players, byte rulesFlags)
	{
		_worlds = worlds;
		_players = players;
		_rulesFlags = rulesFlags;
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
		var rulesFlags = core.Rules.ToFlags();
		var schema = core.Content.Schema;
		var snapshot = new GameSnapshot(worlds, players, rulesFlags);
		return Task.Run(() => snapshot.Encode(schema, cancellationToken), cancellationToken);
	}

	public static Task<GameSnapshot> DecodeAsync(
		byte[] bytes,
		GameContent content,
		CancellationToken cancellationToken = default,
		int maxExpandedBytes = DefaultMaxExpandedBytes)
	{
		ArgumentNullException.ThrowIfNull(bytes);
		ArgumentNullException.ThrowIfNull(content);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxExpandedBytes, 1);
		return Task.Run(() => Decode(bytes, content.Schema, maxExpandedBytes, cancellationToken), cancellationToken);
	}

	public void Apply(GameCore core)
	{
		ArgumentNullException.ThrowIfNull(core);
		if (!core.IsPaused) throw new InvalidOperationException("Pause the game before applying a snapshot.");
		if (core.Resources.HasPendingChanges)
			throw new InvalidOperationException("Apply queued resource changes before applying a snapshot.");
		var rules = MatchRules.FromFlags(_rulesFlags);
		var prepared = new List<GameWorld>();
		try
		{
			foreach (var state in _worlds)
			{
				var world = new GameWorld(GameMap.Build(state.Map, core.Content, state.ChunkSize), core.Content,
					new WorldKey(state.Key), core.Resources) { Rules = rules };
				prepared.Add(world);
				var entities = new Entity[state.Entities.Length];
				var units = new Dictionary<UnitId, Entity>();
				var seenSimulationIds = new HashSet<long>();
				for (var i = 0; i < entities.Length; i++)
				{
					var saved = state.Entities[i];
					var components = new object[saved.Components.Length];
					var signature = new ComponentType[components.Length];
					var seen = new HashSet<Type>();
					for (var j = 0; j < components.Length; j++)
					{
						var component = saved.Components[j];
						if (!core.Content.Components.TryGetBySignature(component.Type, out var type, out var componentType, out var codec) ||
						    !seen.Add(type))
							throw new InvalidDataException($"Unknown or duplicate component '{component.Type}'.");
						var decoded = codec.Decode(component.Bytes);
						if (decoded is Components.SimulationIdComponent simId && simId.Id != 0)
						{
							if (simId.Id < 1 || simId.Id > state.LastSimulationId || !seenSimulationIds.Add(simId.Id))
								throw new InvalidDataException("Invalid simulation identity.");
						}
						components[j] = decoded;
						signature[j] = componentType;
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
				world.RestoreSimulationState(state.Tick, state.LastSimulationId);

				var participants = CollectParticipants(world)
					.ToDictionary(p => p.SectionId, StringComparer.Ordinal);
				foreach (var section in state.Sections)
				{
					if (!participants.TryGetValue(section.SectionId, out var participant))
						throw new InvalidDataException($"Unknown snapshot section '{section.SectionId}'.");

					using var stream = new MemoryStream(section.Bytes, writable: false);
					using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
					var sectionReader = new WorldSnapshotReader(reader, entities);
					participant.ReadSnapshot(sectionReader, world);
					if (stream.Position != stream.Length)
						throw new InvalidDataException($"Snapshot section '{section.SectionId}' has trailing data.");
				}
			}
			core.Rules = rules;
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
		var captured = new CapturedEntity[entities.Length];
		for (var i = 0; i < entities.Length; i++)
		{
			var entity = entities[i];
			world.Units.TryGet(entity, out var id);
			long simulationId = 0;
			var components = world.World.GetAllComponents(entity)
				.Select(component =>
				{
					if (component is null) throw new InvalidDataException("Null snapshot component.");
					if (component is Components.SimulationIdComponent sim)
						simulationId = sim.Id;
					return new ComponentState(ComponentSnapshotCodec.Signature(component.GetType()),
						world.Content.Components.GetOrCreateCodecForCapture(component.GetType()).Encode(component));
				})
				.OrderBy(component => component.Type, StringComparer.Ordinal)
				.ToArray();
			var stableId = id.Value != UnitId.None
				? StableEntityId.FromUnit(id)
				: simulationId > 0
					? StableEntityId.FromSimulation(simulationId)
					: StableEntityId.None;
			captured[i] = new CapturedEntity(entity, stableId, new EntityState(id.Value, components));
		}

		Array.Sort(captured, CompareCapturedEntities);

		var indices = new Dictionary<EntityHandle, int>(captured.Length);
		var saved = new EntityState[captured.Length];
		for (var i = 0; i < captured.Length; i++)
		{
			indices.Add(new EntityHandle(captured[i].Entity), i);
			saved[i] = captured[i].State;
		}

		var participants = CollectParticipants(world);
		var sections = new SectionState[participants.Count];
		for (var i = 0; i < participants.Count; i++)
		{
			var participant = participants[i];
			using var stream = new MemoryStream();
			using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
			{
				participant.WriteSnapshot(new WorldSnapshotWriter(writer, indices), world);
			}
			sections[i] = new SectionState(participant.SectionId, stream.ToArray());
		}

		return new WorldState(world.Key.Value, world.Map.Export(), world.Map.ChunkSize, world.Units.LastIssuedId,
			world.LastSimulationId, world.Tick, saved, sections);
	}

	private static int CompareCapturedEntities(CapturedEntity left, CapturedEntity right)
	{
		var leftKind = left.StableId.IsValid ? left.StableId.Kind : byte.MaxValue;
		var rightKind = right.StableId.IsValid ? right.StableId.Kind : byte.MaxValue;
		var kindCompare = leftKind.CompareTo(rightKind);
		if (kindCompare != 0) return kindCompare;

		if (left.StableId.IsValid)
		{
			var valueCompare = left.StableId.Value.CompareTo(right.StableId.Value);
			if (valueCompare != 0) return valueCompare;
		}

		var leftComponents = left.State.Components;
		var rightComponents = right.State.Components;
		var countCompare = leftComponents.Length.CompareTo(rightComponents.Length);
		if (countCompare != 0) return countCompare;

		for (var i = 0; i < leftComponents.Length; i++)
		{
			var typeCompare = string.Compare(leftComponents[i].Type, rightComponents[i].Type, StringComparison.Ordinal);
			if (typeCompare != 0) return typeCompare;

			var bytesCompare = leftComponents[i].Bytes.AsSpan().SequenceCompareTo(rightComponents[i].Bytes);
			if (bytesCompare != 0) return bytesCompare;
		}

		return 0;
	}

	private static List<IWorldSnapshotParticipant> CollectParticipants(GameWorld world)
	{
		var byId = new SortedDictionary<string, IWorldSnapshotParticipant>(StringComparer.Ordinal);
		foreach (var service in world.Services)
		{
			if (service is IWorldSnapshotParticipant participant)
				byId[participant.SectionId] = participant;
		}
		foreach (var participant in world.Content.Systems.SnapshotParticipants)
		{
			byId.TryAdd(participant.SectionId, participant);
		}
		return [.. byId.Values];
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
			WriteCanonical(writer, worlds, players, core.Rules.ToFlags(), core.Content.Schema, CancellationToken.None);
		return SHA256.HashData(output.ToArray());
	}

	private static void WriteCanonical(BinaryWriter writer, WorldState[] worlds, PlayerEntry[] players,
		byte rulesFlags, SchemaRegistry schema, CancellationToken cancellationToken)
	{
		writer.Write(FormatVersion);
		writer.Write(rulesFlags);
		writer.Write(worlds.Length);
		foreach (var world in worlds)
		{
			cancellationToken.ThrowIfCancellationRequested();
			writer.Write(world.Key);
			writer.Write(JsonSerializer.Serialize(world.Map, schema.Options));
			writer.Write(world.ChunkSize);
			writer.Write(world.LastUnitId);
			writer.Write(world.LastSimulationId);
			writer.Write(world.Tick);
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
			writer.Write(world.Sections.Length);
			foreach (var section in world.Sections)
			{
				cancellationToken.ThrowIfCancellationRequested();
				writer.Write(section.SectionId);
				writer.Write(section.Bytes.Length);
				writer.Write(section.Bytes);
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

	private byte[] Encode(SchemaRegistry schema, CancellationToken cancellationToken)
	{
		using var output = new MemoryStream();
		using (var compressed = new DeflateStream(output, CompressionLevel.Fastest, true))
		using (var writer = new BinaryWriter(compressed, Encoding.UTF8, true))
			WriteCanonical(writer, _worlds, _players, _rulesFlags, schema, cancellationToken);
		return output.ToArray();
	}

	private static GameSnapshot Decode(byte[] bytes, SchemaRegistry schema, int maxExpandedBytes, CancellationToken cancellationToken)
	{
		using var input = new MemoryStream(bytes, false);
		using var deflate = new DeflateStream(input, CompressionMode.Decompress);
		using var expanded = new MemoryStream();
		var buffer = new byte[81920];
		int read;
		long totalRead = 0;
		while ((read = deflate.Read(buffer)) != 0)
		{
			cancellationToken.ThrowIfCancellationRequested();
			totalRead += read;
			if (totalRead > maxExpandedBytes)
				throw new InvalidDataException("Snapshot exceeds maximum expanded size.");
			expanded.Write(buffer, 0, read);
		}
		expanded.Position = 0;
		using var reader = new BinaryReader(expanded, Encoding.UTF8, true);
		if (reader.ReadInt32() != FormatVersion) throw new InvalidDataException("Unknown snapshot version.");
		var rulesFlags = reader.ReadByte();
		_ = MatchRules.FromFlags(rulesFlags);
		var worlds = new WorldState[ReadCount(reader, sizeof(int))];
		var keys = new HashSet<int>();
		for (var i = 0; i < worlds.Length; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var key = reader.ReadInt32();
			if (key <= 0 || !keys.Add(key)) throw new InvalidDataException("Invalid world key.");
			var map = JsonSerializer.Deserialize<Map>(reader.ReadString(), schema.Options);
			var chunkSize = reader.ReadInt32();
			var lastUnitId = reader.ReadInt32();
			var lastSimulationId = reader.ReadInt64();
			if (chunkSize <= 0 || lastUnitId < 0 || lastSimulationId < 0) throw new InvalidDataException("Invalid world state.");
			var tick = reader.ReadInt64();
			if (tick < 0) throw new InvalidDataException("Invalid world tick.");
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
			var sections = new SectionState[ReadCount(reader, sizeof(byte) + sizeof(int))];
			var seenSections = new HashSet<string>(StringComparer.Ordinal);
			for (var j = 0; j < sections.Length; j++)
			{
				cancellationToken.ThrowIfCancellationRequested();
				var sectionId = reader.ReadString();
				if (string.IsNullOrWhiteSpace(sectionId) || !seenSections.Add(sectionId))
					throw new InvalidDataException("Invalid snapshot section id.");
				var data = reader.ReadBytes(ReadCount(reader, sizeof(byte)));
				sections[j] = new SectionState(sectionId, data);
			}
			worlds[i] = new WorldState(key, map, chunkSize, lastUnitId, lastSimulationId, tick, entities, sections);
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
		return new GameSnapshot(worlds, players, rulesFlags);
	}

	private static int ReadCount(BinaryReader reader, int minimumBytes)
	{
		var count = reader.ReadInt32();
		if (count < 0 || count > (reader.BaseStream.Length - reader.BaseStream.Position) / minimumBytes)
			throw new InvalidDataException("Invalid snapshot length.");
		return count;
	}

	private sealed record ComponentState(string Type, byte[] Bytes);
	private sealed record EntityState(int UnitId, ComponentState[] Components);
	private readonly record struct CapturedEntity(Entity Entity, StableEntityId StableId, EntityState State);
	private sealed record SectionState(string SectionId, byte[] Bytes);
	private sealed record PlayerEntry(int PlayerId, byte[] Data);
	private sealed record WorldState(int Key, Map Map, int ChunkSize, int LastUnitId, long LastSimulationId, long Tick,
		EntityState[] Entities, SectionState[] Sections);
}
