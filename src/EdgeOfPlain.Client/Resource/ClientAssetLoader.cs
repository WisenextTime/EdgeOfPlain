using System;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Mods;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Client.Resource;

public static class ClientAssetLoader
{
	public static bool Register<T>(
		ModResourcePipeline pipeline,
		ClientAssetCatalog catalog,
		string directory,
		Func<UPath, bool>? filter = null) where T : class
		=> pipeline.TryRegister(directory, resources => LoadFolder<T>(resources, catalog, filter));

	public static void LoadFolder<T>(
		ModResourceDirectory directory,
		ClientAssetCatalog catalog,
		Func<UPath, bool>? filter = null) where T : class
	{
		ArgumentNullException.ThrowIfNull(catalog);

		foreach (var file in directory.Files)
		{
			if (filter is not null && !filter(file)) continue;

			try
			{
				catalog.Get<T>(file);
			}
			catch (Exception e)
			{
				LogUtils.Logger(typeof(ClientAssetLoader))
					.LogError("Failed to load client asset '{File}': {EMessage}", file, e.Message);
			}
		}
	}
}
