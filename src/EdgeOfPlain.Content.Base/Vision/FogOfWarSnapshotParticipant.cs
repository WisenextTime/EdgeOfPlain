using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Vision;

public sealed class FogOfWarSnapshotParticipant : IWorldSnapshotParticipant
{
	public const string Id = "base:fog_of_war";

	public string SectionId => Id;

	public void WriteSnapshot(WorldSnapshotWriter writer, GameWorld world)
	{
		FogOfWarService.GetOrCreate(world).WriteSnapshot(writer.Writer);
	}

	public void ReadSnapshot(WorldSnapshotReader reader, GameWorld world)
	{
		FogOfWarService.GetOrCreate(world).ReadSnapshot(reader.Reader, world);
	}
}
