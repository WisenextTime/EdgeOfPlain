using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.Core;

public static class CoreBootstrap
{
	public static void RegisterDefaultTomlConverters(SchemaRegistry schema)
		=> schema.RegisterDefaultConverters();

	public static void RegisterDefaultResourceOperators(AssetReader assets, SchemaRegistry schema)
	{
		assets.RegisterDefaultOperators();
		assets.TryRegister(MapOperatorBuilder.Create(schema));
	}
}
