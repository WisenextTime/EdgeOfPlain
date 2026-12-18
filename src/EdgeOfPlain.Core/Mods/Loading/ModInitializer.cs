using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Mods;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Core.Mods.Loading;

internal static class ModInitializer
{
	public static IReadOnlyList<Mod> Initialize(IReadOnlyList<Mod> ordered)
	{
		ArgumentNullException.ThrowIfNull(ordered);

		var loaded = new List<Mod>(ordered.Count);
		foreach (var mod in ordered)
		{
			var missingDependency = FindMissingDependency(mod, loaded);
			if (missingDependency is not null)
				throw new ModLoadException(mod.ModInfo.Id, ModLoadPhase.Initialization, null,
					BundlersManager.GetMessage("error-mod-dependency-not-loaded",
						("mod", mod.ModInfo.Id), ("dependency", missingDependency)));

			InitializeCore(mod);

			LogUtils.Logger(typeof(ModInitializer)).LogInformation(
				"Mod '{ModInfoId}' initialized.", mod.ModInfo.Id);
			loaded.Add(mod);
		}

		return loaded.AsReadOnly();
	}

	private static void InitializeCore(Mod mod)
	{
		var context = new ModContext(mod);
		var registerTypes = mod.RegisterTypes ?? [];

		try
		{
			foreach (var registerType in registerTypes) ContentTypeRegistry.RegisterType(registerType);
			mod.Preload();
			mod.InitMod(context);
		}
		catch(Exception e)
		{
			context.Return();
			var message = BundlersManager.GetMessage("error-mod-initialize-failed",
				("mod", mod.ModInfo.Id), ("error", e.Message));
			LogUtils.Logger(typeof(ModInitializer))
				.LogError("{Error}\n{Exception}", message, e.ToString());
			throw new ModLoadException(mod.ModInfo.Id, ModLoadPhase.Initialization, null,
				message, e);
		}
		finally
		{
			context.Dispose();
		}
	}

	private static string? FindMissingDependency(Mod mod, IReadOnlyList<Mod> loaded)
	{
		var dependence = mod.ModInfo.Dependence;
		if (dependence is null) return null;

		foreach (var required in dependence)
		{
			if (string.IsNullOrEmpty(required.Id)) continue;

			var found = false;
			foreach (var loadedMod in loaded)
			{
				if (!string.Equals(loadedMod.ModInfo.Id, required.Id, StringComparison.Ordinal)) continue;
				found = true;
				break;
			}

			if (!found) return required.Id;
		}

		return null;
	}
}
