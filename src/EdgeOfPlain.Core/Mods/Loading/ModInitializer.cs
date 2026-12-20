using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Game;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Core.Mods.Loading;

internal static class ModInitializer
{
	public static IReadOnlyList<Mod> Initialize(
		IReadOnlyList<Mod> ordered,
		GameContent content,
		AssetReader? assets = null)
	{
		ArgumentNullException.ThrowIfNull(ordered);
		ArgumentNullException.ThrowIfNull(content);

		var loaded = new List<Mod>(ordered.Count);
		foreach (var mod in ordered)
		{
			var missingDependency = FindMissingDependency(mod, loaded);
			if (missingDependency is not null)
				throw new ModLoadException(mod.ModInfo.Id, ModLoadPhase.Initialization, null,
					content.Localization.GetMessage("error-mod-dependency-not-loaded",
						("mod", mod.ModInfo.Id), ("dependency", missingDependency)));

			InitializeCore(mod, content, assets);

			LogUtils.Logger(typeof(ModInitializer)).LogInformation(
				"Mod '{ModInfoId}' initialized.", mod.ModInfo.Id);
			loaded.Add(mod);
		}

		return loaded.AsReadOnly();
	}

	private static void InitializeCore(Mod mod, GameContent content, AssetReader? assets)
	{
		var context = new ModContext(mod, content, assets);
		var registerTypes = mod.RegisterTypes ?? [];
		var registeredSchemaTypes = new List<Type>(registerTypes.Length);

		try
		{
			foreach (var registerType in registerTypes)
			{
				content.Schema.RegisterType(registerType);
				registeredSchemaTypes.Add(registerType);
			}
			mod.Preload();
			mod.InitMod(context);
		}
		catch (Exception e)
		{
			context.Return();
			for (var i = registeredSchemaTypes.Count - 1; i >= 0; i--)
				content.Schema.TryUnregisterType(registeredSchemaTypes[i]);
			var message = content.Localization.GetMessage("error-mod-initialize-failed",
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
