using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.Core;

public static class CoreBootstrap
{
	public static void RegisterDefaultTomlConverters()
	{
		TomlynUtils.RegisterConverter(new Fixed64Converter());
		TomlynUtils.RegisterConverter(new Vector2DConverter());
		TomlynUtils.RegisterConverter(new NineSliceSerializer());
		TomlynUtils.RegisterConverter(new ColorFSerializer());
	}

	public static void RegisterDefaultResourceOperators()
	{
		AssetsManager.RegisterResourceOperator(TextOperatorBuilder.Build);
		AssetsManager.RegisterResourceOperator(BufferOperatorBuilder.Build);
		AssetsManager.RegisterResourceOperator(TextureAtlasOperatorBuilder.Build);
		AssetsManager.RegisterResourceOperator(MapOperatorBuilder.Build);
	}
}
