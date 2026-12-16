using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Game.Worlds.Maps;

namespace EdgeOfPlain.Core.Net.Client;

public interface IMapCache
{
	bool TryGet(WorldKey key, string mapId, string checksum, out Map map);
}