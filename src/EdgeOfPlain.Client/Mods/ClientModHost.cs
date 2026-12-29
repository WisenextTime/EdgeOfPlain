using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EdgeOfPlain.Client.Api.Mods;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Client.Mods;

public sealed class ClientModSession : IDisposable
{
	private readonly List<(ClientMod Mod, ClientModContext Context)> _entries;
	private readonly List<ClientModAssemblyLoadContext> _contexts;
	private bool _disposed;

	internal ClientModSession(
		List<(ClientMod Mod, ClientModContext Context)> entries,
		List<ClientModAssemblyLoadContext> contexts,
		IReadOnlyList<ModLoadIssue> loadIssues)
	{
		_entries = entries;
		_contexts = contexts;
		LoadedMods = [.. entries.Select(static e => e.Mod)];
		LoadIssues = loadIssues;
	}

	public IReadOnlyList<ClientMod> LoadedMods { get; }

	public IReadOnlyList<ModLoadIssue> LoadIssues { get; }

	public void Dispose()
	{
		if (_disposed) return;
		_disposed = true;

		for (var i = _entries.Count - 1; i >= 0; i--)
		{
			var (mod, context) = _entries[i];
			try
			{
				mod.Dispose();
			}
			catch (Exception e)
			{
				LogUtils.Logger<ClientModSession>().LogError(
					"Error disposing client mod '{ModId}': {Error}", mod.ModInfo.Id, e.Message);
			}

			context.Rollback();
			context.Dispose();
			mod.UnbindInfo();
		}
		_entries.Clear();

		for (var i = _contexts.Count - 1; i >= 0; i--)
			_contexts[i].Unload();
		_contexts.Clear();
	}
}

public static class ClientModHost
{
	public static ClientModSession Load(
		IClientHost client,
		EngineSession session,
		IReadOnlyList<ClientMod>? builtInMods = null,
		bool strict = true)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(session);

		var entries = new List<(ClientMod Mod, ClientModContext Context)>();
		var contexts = new List<ClientModAssemblyLoadContext>();
		var contextsById = new Dictionary<string, ClientModAssemblyLoadContext>(StringComparer.OrdinalIgnoreCase);
		var scannedAssemblies = new HashSet<Assembly>();
		var loadIssues = new List<ModLoadIssue>();

		try
		{
			if (builtInMods is not null)
			{
				foreach (var mod in builtInMods)
				{
					scannedAssemblies.Add(mod.GetType().Assembly);
					var context = new ClientModContext(mod, client, session);
					try
					{
						mod.InitClient(context);
						entries.Add((mod, context));
					}
					catch (Exception e)
					{
						context.Rollback();
						context.Dispose();
						var message = $"Client mod '{mod.ModInfo.Id}' failed to initialize: {e.Message}";
						LogUtils.Logger(typeof(ClientModHost)).LogError("{Error}\n{Exception}", message, e.ToString());
						if (strict)
							throw new ModLoadException(mod.ModInfo.Id, ModLoadPhase.Initialization, null, message, e);
						loadIssues.Add(new ModLoadIssue(mod.ModInfo.Id, ModLoadPhase.Initialization, null, message));
					}
				}
			}

			var packagesById = session.Packages.ToDictionary(
				static p => p.ModId,
				static p => p,
				StringComparer.OrdinalIgnoreCase);

			// 1. Discover ClientMod entry points co-located inside gameplay mod assemblies (single-DLL mods).
			var loadedModsById = session.LoadedMods
				.GroupBy(static m => m.ModInfo.Id, StringComparer.OrdinalIgnoreCase);
			foreach (var group in loadedModsById)
			{
				if (!packagesById.TryGetValue(group.Key, out var package) || package.Info is not { } info)
					continue;

				foreach (var gameplayMod in group)
				{
					var assembly = gameplayMod.GetType().Assembly;
					if (assembly == typeof(Mod).Assembly || !scannedAssemblies.Add(assembly))
						continue;

					var discovered = CreateClientModsFromAssembly(assembly, info, package.ZipPath, strict, loadIssues);
					InitializeDiscovered(discovered, info, package.ZipPath, client, session, entries, strict, loadIssues);
				}
			}

			// 2. Discover optional client-only assemblies under Client/*.dll inside mod packages.
			foreach (var package in session.Packages)
			{
				if (!package.HasClientAssemblies) continue;
				if (package.Info is not { } info) continue;
				if (!session.ExtractedModDirectories.TryGetValue(package.ModId, out var extractedDir)) continue;

				var clientDir = Path.Combine(extractedDir, ModPackage.ClientDirectoryName);
				if (!Directory.Exists(clientDir)) continue;

				var assemblies = ManagedAssemblies(clientDir);
				if (assemblies.Count == 0) continue;

				var loadContext = new ClientModAssemblyLoadContext(
					package.ModId, clientDir, assemblies, session, contexts);

				if (info.Dependence is { } dependencies)
				{
					foreach (var dep in dependencies)
					{
						if (string.IsNullOrWhiteSpace(dep.Id)) continue;
						if (contextsById.TryGetValue(dep.Id, out var depContext))
							loadContext.AddProvider(depContext);
					}
				}

				contexts.Add(loadContext);
				contextsById[package.ModId] = loadContext;

				var modInstances = CreateClientMods(info, assemblies, loadContext, scannedAssemblies, strict, loadIssues);
				InitializeDiscovered(modInstances, info, package.ZipPath, client, session, entries, strict, loadIssues);
			}

			client.Themes.ResolveInheritance();

			return new ClientModSession(entries, contexts, loadIssues.AsReadOnly());
		}
		catch
		{
			for (var i = entries.Count - 1; i >= 0; i--)
			{
				var (mod, context) = entries[i];
				try
				{
					mod.Dispose();
				}
				catch (Exception e)
				{
					LogUtils.Logger(typeof(ClientModHost)).LogError(
						"Error disposing client mod '{ModId}' during rollback: {Error}", mod.ModInfo.Id, e.Message);
				}
				context.Rollback();
				context.Dispose();
				mod.UnbindInfo();
			}

			for (var i = contexts.Count - 1; i >= 0; i--)
				contexts[i].Unload();

			throw;
		}
	}

	private static void InitializeDiscovered(
		IReadOnlyList<ClientMod> mods,
		ModInfo info,
		string packagePath,
		IClientHost client,
		EngineSession session,
		List<(ClientMod Mod, ClientModContext Context)> entries,
		bool strict,
		List<ModLoadIssue> loadIssues)
	{
		foreach (var mod in mods)
		{
			mod.BindInfo(info);
			var modContext = new ClientModContext(mod, client, session);
			try
			{
				mod.InitClient(modContext);
				entries.Add((mod, modContext));
				LogUtils.Logger(typeof(ClientModHost)).LogInformation(
					"Client mod '{ModId}' ({Type}) initialized.", info.Id, mod.GetType().FullName);
			}
			catch (Exception e)
			{
				modContext.Rollback();
				modContext.Dispose();
				mod.UnbindInfo();
				var message = $"Client mod '{info.Id}' failed to initialize: {e.Message}";
				LogUtils.Logger(typeof(ClientModHost)).LogError("{Error}\n{Exception}", message, e.ToString());
				if (strict)
					throw new ModLoadException(info.Id, ModLoadPhase.Initialization, packagePath, message, e);
				loadIssues.Add(new ModLoadIssue(info.Id, ModLoadPhase.Initialization, packagePath, message));
			}
		}
	}

	private static List<ClientMod> CreateClientMods(
		ModInfo info,
		IReadOnlyList<string> assemblies,
		ClientModAssemblyLoadContext loadContext,
		HashSet<Assembly> scannedAssemblies,
		bool strict,
		List<ModLoadIssue> loadIssues)
	{
		var mods = new List<ClientMod>();

		foreach (var assemblyPath in assemblies)
		{
			var name = ClientModAssemblyLoadContext.ReadAssemblyName(assemblyPath);
			if (name is not null && loadContext.IsShared(name))
				continue;

			Assembly assembly;
			try
			{
				assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
			}
			catch (Exception e)
			{
				var message = $"Client mod '{info.Id}': failed to load assembly '{Path.GetFileName(assemblyPath)}': {e.Message}";
				LogUtils.Logger(typeof(ClientModHost)).LogError("{Error}", message);
				if (strict)
					throw new ModLoadException(info.Id, ModLoadPhase.Discovery, assemblyPath, message, e);
				loadIssues.Add(new ModLoadIssue(info.Id, ModLoadPhase.Discovery, assemblyPath, message));
				continue;
			}

			if (!scannedAssemblies.Add(assembly))
				continue;

			mods.AddRange(CreateClientModsFromAssembly(assembly, info, assemblyPath, strict, loadIssues));
		}

		return mods;
	}

	private static List<ClientMod> CreateClientModsFromAssembly(
		Assembly assembly,
		ModInfo info,
		string assemblyPath,
		bool strict,
		List<ModLoadIssue> loadIssues)
	{
		var mods = new List<ClientMod>();

		foreach (var type in GetTypes(assembly, info.Id, assemblyPath, strict, loadIssues))
		{
			if (type is not { IsAbstract: false, IsInterface: false }) continue;
			if (!typeof(ClientMod).IsAssignableFrom(type)) continue;

			try
			{
				if (Activator.CreateInstance(type) is ClientMod mod)
					mods.Add(mod);
			}
			catch (Exception e)
			{
				var message = $"Client mod '{info.Id}': failed to create entry point '{type.FullName}': {e.Message}";
				LogUtils.Logger(typeof(ClientModHost)).LogError("{Error}", message);
				if (strict)
					throw new ModLoadException(info.Id, ModLoadPhase.Discovery, assemblyPath, message, e);
				loadIssues.Add(new ModLoadIssue(info.Id, ModLoadPhase.Discovery, assemblyPath, message));
			}
		}

		return mods;
	}

	private static List<string> ManagedAssemblies(string directory)
	{
		var assemblies = new List<string>();

		foreach (var file in Directory.EnumerateFiles(directory, "*.dll", SearchOption.AllDirectories))
		{
			var relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
			if (relative.StartsWith("runtimes/", StringComparison.OrdinalIgnoreCase)) continue;
			if (ClientModAssemblyLoadContext.ReadAssemblyName(file) is null) continue;
			assemblies.Add(file);
		}

		return assemblies;
	}

	private static IEnumerable<Type> GetTypes(
		Assembly assembly,
		string modId,
		string assemblyPath,
		bool strict,
		List<ModLoadIssue> loadIssues)
	{
		try
		{
			return assembly.GetTypes();
		}
		catch (ReflectionTypeLoadException e)
		{
			string? firstMessage = null;
			foreach (var loaderException in e.LoaderExceptions)
			{
				if (loaderException is null) continue;
				var message = $"Client mod '{modId}': type load error in '{assembly.GetName().Name}': {loaderException.Message}";
				firstMessage ??= message;
				LogUtils.Logger(typeof(ClientModHost)).LogError("{Error}", message);
				if (!strict)
					loadIssues.Add(new ModLoadIssue(modId, ModLoadPhase.Discovery, assemblyPath, message));
			}

			if (strict)
				throw new ModLoadException(modId, ModLoadPhase.Discovery, assemblyPath, firstMessage ?? e.Message, e);

			return e.Types.Where(type => type is not null)!;
		}
	}
}
