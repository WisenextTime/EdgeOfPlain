using System;
using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Snapshots;

public interface IWorldSnapshotParticipant
{
	string SectionId { get; }

	void WriteSnapshot(WorldSnapshotWriter writer, GameWorld world);

	void ReadSnapshot(WorldSnapshotReader reader, GameWorld world);
}

public sealed class WorldSnapshotWriter(BinaryWriter writer, IReadOnlyDictionary<EntityHandle, int> entityIndices)
{
	public BinaryWriter Writer { get; } = writer ?? throw new ArgumentNullException(nameof(writer));

	public int GetEntityIndex(EntityHandle handle) => entityIndices[handle];
}

public sealed class WorldSnapshotReader(BinaryReader reader, Arch.Core.Entity[] entities)
{
	public BinaryReader Reader { get; } = reader ?? throw new ArgumentNullException(nameof(reader));

	public int EntityCount => entities.Length;

	public Arch.Core.Entity GetEntity(int index)
	{
		if ((uint)index >= (uint)entities.Length)
			throw new InvalidDataException("Invalid entity reference.");
		return entities[index];
	}

	public EntityHandle GetEntityHandle(int index) => new(GetEntity(index));

	public int ReadCount(int minimumBytes)
	{
		var count = Reader.ReadInt32();
		if (count < 0 || count > (Reader.BaseStream.Length - Reader.BaseStream.Position) / minimumBytes)
			throw new InvalidDataException("Invalid snapshot length.");
		return count;
	}
}
