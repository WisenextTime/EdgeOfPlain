using System;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Core.Content;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Mods;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Core.Mods.Loading;

internal static class ModLoadOrder
{
	private enum DependencyState { Satisfied, Waiting, Broken }

	public static IReadOnlyList<Mod> Resolve(IReadOnlyList<Mod> registered)
	{
		ArgumentNullException.ThrowIfNull(registered);

		var coreMod = ResolveCoreMod(registered);
		var byId = new Dictionary<string, Mod>(registered.Count + 1, StringComparer.Ordinal);
		foreach (var mod in registered) byId[mod.ModInfo.Id] = mod;
		byId[coreMod.ModInfo.Id] = coreMod;

		var ordered = new List<Mod>(registered.Count + 1) { coreMod };
		var placed = new HashSet<string>(StringComparer.Ordinal) { coreMod.ModInfo.Id };
		var pending = registered.Where(mod => !ReferenceEquals(mod, coreMod)).ToList();
		pending.Sort(CompareIds);

		while (pending.Count > 0)
		{
			var ready = FindReady(pending, placed, byId);
			if (ready >= 0)
			{
				var mod = pending[ready];
				pending.RemoveAt(ready);
				ordered.Add(mod);
				placed.Add(mod.ModInfo.Id);
				continue;
			}

			var broken = FindBroken(pending, placed, byId, out var problem);
			if (broken >= 0)
			{
				var mod = pending[broken];
				var message = BundlersManager.GetMessage("error-mod-cannot-load",
					("mod", mod.ModInfo.Id), ("problem", problem));
				LogUtils.Logger(typeof(ModLoadOrder)).LogError("{Error}", message);

				throw new ModLoadException(mod.ModInfo.Id, ModLoadPhase.Initialization, null,
					message);
			}

			var cycle = string.Join(", ", pending.Select(mod => mod.ModInfo.Id));
			var cycleMessage = BundlersManager.GetMessage("error-mod-dependency-cycle",
				("mods", cycle));
			LogUtils.Logger(typeof(ModLoadOrder)).LogError("{Error}", cycleMessage);

			throw new ModLoadException(null, ModLoadPhase.Initialization, null,
				cycleMessage);
		}

		LogUtils.Logger(typeof(ModLoadOrder)).LogInformation(
			"Resolved mod load order: {Order}.",
			string.Join(" → ", ordered.Select(mod => mod.ModInfo.Id)));

		return ordered.AsReadOnly();
	}

	private static Mod ResolveCoreMod(IReadOnlyList<Mod> registered)
	{
		foreach (var mod in registered)
			if (mod is Base)
				return mod;

		return new Base();
	}

	private static int FindReady(
		List<Mod> pending,
		HashSet<string> placed,
		Dictionary<string, Mod> byId)
	{
		for (var i = 0; i < pending.Count; i++)
		{
			if (GetState(pending[i], placed, byId, out _) == DependencyState.Satisfied)
				return i;
		}

		return -1;
	}

	private static int FindBroken(
		List<Mod> pending,
		HashSet<string> placed,
		Dictionary<string, Mod> byId,
		out string? problem)
	{
		for (var i = 0; i < pending.Count; i++)
		{
			if (GetState(pending[i], placed, byId, out problem) == DependencyState.Broken)
				return i;
		}

		problem = null;
		return -1;
	}

	private static DependencyState GetState(
		Mod mod,
		HashSet<string> placed,
		Dictionary<string, Mod> byId,
		out string? problem)
	{
		problem = null;
		var dependence = mod.ModInfo.Dependence;
		if (dependence is null) return DependencyState.Satisfied;

		var waiting = false;
		foreach (var required in dependence)
		{
			if (string.IsNullOrEmpty(required.Id))
			{
				problem = BundlersManager.GetMessage("error-mod-dependency-id-missing");
				return DependencyState.Broken;
			}

			if (!byId.TryGetValue(required.Id, out var provider))
			{
				problem = BundlersManager.GetMessage("error-mod-dependency-not-registered",
					("dependency", required.Id));
				return DependencyState.Broken;
			}

			if (provider.ModInfo.Version is null || required.Version is null)
			{
				problem = BundlersManager.GetMessage("error-mod-dependency-version-missing",
					("dependency", required.Id));
				return DependencyState.Broken;
			}

			if (provider.ModInfo.Version < required.Version)
			{
				problem = BundlersManager.GetMessage("error-mod-dependency-version-too-old",
					("dependency", required.Id), ("required", $"{required.Version}"),
					("actual", $"{provider.ModInfo.Version}"));
				return DependencyState.Broken;
			}

			if (!placed.Contains(required.Id)) waiting = true;
		}

		return waiting ? DependencyState.Waiting : DependencyState.Satisfied;
	}

	private static int CompareIds(Mod left, Mod right)
		=> string.Compare(left.ModInfo.Id, right.ModInfo.Id, StringComparison.Ordinal);

	public static IReadOnlyList<T> OrderInfos<T>(IReadOnlyList<T> items, Func<T, ModInfo> getInfo)
	{
		ArgumentNullException.ThrowIfNull(items);
		ArgumentNullException.ThrowIfNull(getInfo);

		var byId = new Dictionary<string, T>(items.Count, StringComparer.Ordinal);
		var unidentified = new List<T>();

		foreach (var item in items)
		{
			var id = getInfo(item).Id;
			if (string.IsNullOrEmpty(id)) unidentified.Add(item);
			else byId.TryAdd(id, item);
		}

		var pending = byId.Values.OrderBy(item => getInfo(item).Id, StringComparer.Ordinal).ToList();
		var ordered = new List<T>(items.Count);
		var placed = new HashSet<string>(StringComparer.Ordinal);

		while (pending.Count > 0)
		{
			var ready = FindReadyInfo(pending, byId, placed, getInfo);
			if (ready < 0)
			{
				var message = BundlersManager.GetMessage("warning-mod-package-dependency-cycle",
					("mods", string.Join(", ", pending.Select(item => getInfo(item).Id))));
				LogUtils.Logger(typeof(ModLoadOrder)).LogWarning("{Warning}", message);
				break;
			}

			var next = pending[ready];
			pending.RemoveAt(ready);
			ordered.Add(next);
			placed.Add(getInfo(next).Id);
		}

		ordered.AddRange(pending);
		ordered.AddRange(unidentified);

		return ordered.AsReadOnly();
	}

	private static int FindReadyInfo<T>(
		List<T> pending,
		Dictionary<string, T> byId,
		HashSet<string> placed,
		Func<T, ModInfo> getInfo)
	{
		for (var i = 0; i < pending.Count; i++)
		{
			if (InfoDependenciesPlaced(getInfo(pending[i]), byId, placed)) return i;
		}

		return -1;
	}

	private static bool InfoDependenciesPlaced<T>(
		ModInfo info,
		Dictionary<string, T> byId,
		HashSet<string> placed)
	{
		if (info.Dependence is not { } dependence) return true;

		foreach (var required in dependence)
		{
			if (string.IsNullOrEmpty(required.Id)) continue;
			if (!byId.ContainsKey(required.Id)) continue;
			if (!placed.Contains(required.Id)) return false;
		}

		return true;
	}
}
