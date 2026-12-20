using System;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Logging;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Core.Mods.Loading;

internal static class ModLoadOrder
{
	private enum DependencyState { Satisfied, Waiting, Broken }

	public static IReadOnlyList<Mod> Resolve(
		IReadOnlyList<Mod> registered,
		LocalizationStore? localization = null,
		string? primaryModId = null)
	{
		ArgumentNullException.ThrowIfNull(registered);
		var loc = localization ?? LocalizationStore.DefaultFallback;

		var byId = new Dictionary<string, Mod>(registered.Count, StringComparer.Ordinal);
		foreach (var mod in registered) byId[mod.ModInfo.Id] = mod;

		var ordered = new List<Mod>(registered.Count);
		var placed = new HashSet<string>(StringComparer.Ordinal);
		var pending = new List<Mod>(registered.Count);

		Mod? primary = null;
		if (!string.IsNullOrEmpty(primaryModId) && byId.TryGetValue(primaryModId, out var foundPrimary))
		{
			primary = foundPrimary;
			ordered.Add(primary);
			placed.Add(primary.ModInfo.Id);
		}

		foreach (var mod in registered)
		{
			if (!ReferenceEquals(mod, primary))
				pending.Add(mod);
		}

		pending.Sort(CompareIds);

		while (pending.Count > 0)
		{
			var ready = FindReady(pending, placed, byId, loc);
			if (ready >= 0)
			{
				var mod = pending[ready];
				pending.RemoveAt(ready);
				ordered.Add(mod);
				placed.Add(mod.ModInfo.Id);
				continue;
			}

			var broken = FindBroken(pending, placed, byId, loc, out var problem);
			if (broken >= 0)
			{
				var mod = pending[broken];
				var message = loc.GetMessage("error-mod-cannot-load",
					("mod", mod.ModInfo.Id), ("problem", problem));
				LogUtils.Logger(typeof(ModLoadOrder)).LogError("{Error}", message);

				throw new ModLoadException(mod.ModInfo.Id, ModLoadPhase.Initialization, null,
					message);
			}

			var cycle = string.Join(", ", pending.Select(mod => mod.ModInfo.Id));
			var cycleMessage = loc.GetMessage("error-mod-dependency-cycle",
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

	private static int FindReady(
		List<Mod> pending,
		HashSet<string> placed,
		Dictionary<string, Mod> byId,
		LocalizationStore loc)
	{
		for (var i = 0; i < pending.Count; i++)
		{
			if (GetState(pending[i], placed, byId, loc, out _) == DependencyState.Satisfied)
				return i;
		}

		return -1;
	}

	private static int FindBroken(
		List<Mod> pending,
		HashSet<string> placed,
		Dictionary<string, Mod> byId,
		LocalizationStore loc,
		out string? problem)
	{
		for (var i = 0; i < pending.Count; i++)
		{
			if (GetState(pending[i], placed, byId, loc, out problem) == DependencyState.Broken)
				return i;
		}

		problem = null;
		return -1;
	}

	private static DependencyState GetState(
		Mod mod,
		HashSet<string> placed,
		Dictionary<string, Mod> byId,
		LocalizationStore loc,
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
				problem = loc.GetMessage("error-mod-dependency-id-missing");
				return DependencyState.Broken;
			}

			if (!byId.TryGetValue(required.Id, out var provider))
			{
				problem = loc.GetMessage("error-mod-dependency-not-registered",
					("dependency", required.Id));
				return DependencyState.Broken;
			}

			if (provider.ModInfo.Version is null || required.Version is null)
			{
				problem = loc.GetMessage("error-mod-dependency-version-missing",
					("dependency", required.Id));
				return DependencyState.Broken;
			}

			if (provider.ModInfo.Version < required.Version)
			{
				problem = loc.GetMessage("error-mod-dependency-version-too-old",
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

	public static IReadOnlyList<T> OrderInfos<T>(
		IReadOnlyList<T> items,
		Func<T, ModInfo> getInfo,
		LocalizationStore? localization = null)
	{
		ArgumentNullException.ThrowIfNull(items);
		ArgumentNullException.ThrowIfNull(getInfo);
		var loc = localization ?? LocalizationStore.DefaultFallback;

		var byId = new Dictionary<string, T>(items.Count, StringComparer.Ordinal);
		var unidentified = new List<T>();

		foreach (var item in items)
		{
			var id = getInfo(item).Id;
			if (string.IsNullOrEmpty(id))
			{
				unidentified.Add(item);
			}
			else if (!byId.TryAdd(id, item))
			{
				var message = loc.GetMessage("error-mod-duplicate-id", ("mod", id));
				LogUtils.Logger(typeof(ModLoadOrder)).LogError("{Error}", message);
				throw new ModLoadException(id, ModLoadPhase.Discovery, null, message);
			}
		}

		var pending = byId.Values.OrderBy(item => getInfo(item).Id, StringComparer.Ordinal).ToList();
		var ordered = new List<T>(items.Count);
		var placed = new HashSet<string>(StringComparer.Ordinal);

		while (pending.Count > 0)
		{
			var ready = FindReadyInfo(pending, byId, placed, getInfo);
			if (ready < 0)
			{
				var message = loc.GetMessage("warning-mod-package-dependency-cycle",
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
