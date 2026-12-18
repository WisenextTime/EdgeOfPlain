using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Net.Client;

public interface IMapCache
{
	bool TryGet(WorldKey key, string mapId, string checksum, out Map map);
}