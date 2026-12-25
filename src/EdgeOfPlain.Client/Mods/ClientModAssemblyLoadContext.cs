using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Mods.Loading;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Client.Mods;

internal sealed class ClientModAssemblyLoadContext : AssemblyLoadContext
{
	internal static readonly IReadOnlySet<string> DefaultClientSharedAssemblies = BuildDefaultSharedAssemblies();

	[ThreadStatic]
	private static HashSet<string>? _resolving;

	private readonly Lock _gate = new();
	private readonly EngineSession _session;
	private readonly IReadOnlySet<string> _sharedAssemblies;
	private readonly List<AssemblyDependencyResolver> _resolvers = [];
	private readonly Dictionary<string, string> _ownAssemblies = new(StringComparer.OrdinalIgnoreCase);
	private readonly List<ClientModAssemblyLoadContext> _providers = [];
	private readonly List<ClientModAssemblyLoadContext> _allContexts;
	private readonly string _directory;

	public ClientModAssemblyLoadContext(
		string modId,
		string directory,
		IReadOnlyList<string> mainAssemblies,
		EngineSession session,
		List<ClientModAssemblyLoadContext> allContexts,
		IReadOnlySet<string>? sharedAssemblies = null)
		: base($"client:{modId}", isCollectible: true)
	{
		ModId = modId;
		_directory = directory;
		_session = session;
		_allContexts = allContexts;
		_sharedAssemblies = sharedAssemblies ?? DefaultClientSharedAssemblies;

		foreach (var assembly in mainAssemblies)
		{
			var manifest = Path.ChangeExtension(assembly, ".deps.json");
			if (File.Exists(manifest)) _resolvers.Add(new AssemblyDependencyResolver(assembly));

			var name = ReadAssemblyName(assembly);
			if (name is not null && !_sharedAssemblies.Contains(name))
				_ownAssemblies[name] = assembly;
		}
	}

	public string ModId { get; }

	public bool IsShared(string assemblyName) => _sharedAssemblies.Contains(assemblyName);

	public bool Ships(string assemblyName) => _ownAssemblies.ContainsKey(assemblyName);

	public void AddProvider(ClientModAssemblyLoadContext provider)
	{
		ArgumentNullException.ThrowIfNull(provider);
		if (ReferenceEquals(provider, this) || _providers.Contains(provider)) return;
		_providers.Add(provider);
	}

	protected override Assembly? Load(AssemblyName assemblyName)
	{
		var name = assemblyName.Name;
		if (name is null) return null;
		if (_sharedAssemblies.Contains(name)) return null;

		_resolving ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (!_resolving.Add(name)) return null;

		try
		{
			if (_session.TryResolveModAssembly(ModId, assemblyName) is { } gameplayAssembly)
			{
				LogUtils.Logger(typeof(ClientModAssemblyLoadContext)).LogDebug(
					"Client mod '{ModId}' resolves assembly '{AssemblyName}' from gameplay mod session.",
					ModId, name);
				return gameplayAssembly;
			}

			foreach (var provider in _providers)
			{
				if (!provider.Ships(name)) continue;
				if (provider.TryLoadOwn(assemblyName) is { } provided)
				{
					LogUtils.Logger(typeof(ClientModAssemblyLoadContext)).LogDebug(
						"Client mod '{ModId}' resolves assembly '{AssemblyName}' from dependency '{ProviderModId}'.",
						ModId, name, provider.ModId);
					return provided;
				}
			}

			foreach (var other in _allContexts)
			{
				if (ReferenceEquals(other, this) || !other.Ships(name)) continue;
				if (other.TryLoadOwn(assemblyName) is { } sharedClient)
					return sharedClient;
			}

			return TryLoadOwn(assemblyName);
		}
		finally
		{
			_resolving.Remove(name);
		}
	}

	internal Assembly? TryLoadOwn(AssemblyName assemblyName)
	{
		var name = assemblyName.Name;
		if (name is null) return null;

		lock (_gate)
		{
			foreach (var loaded in Assemblies)
			{
				if (string.Equals(loaded.GetName().Name, name, StringComparison.OrdinalIgnoreCase))
					return loaded;
			}

			if (_ownAssemblies.TryGetValue(name, out var own)) return LoadFromPath(own);

			foreach (var resolver in _resolvers)
			{
				var path = resolver.ResolveAssemblyToPath(assemblyName);
				if (path is not null && File.Exists(path)) return LoadFromPath(path);
			}

			var sibling = Path.Combine(_directory, name + ".dll");
			if (File.Exists(sibling)) return LoadFromPath(sibling);
		}

		return null;

		Assembly LoadFromPath(string path)
		{
			try
			{
				return LoadFromAssemblyPath(path);
			}
			catch (FileLoadException)
			{
				foreach (var loaded in Assemblies)
				{
					if (string.Equals(loaded.GetName().Name, name, StringComparison.OrdinalIgnoreCase))
						return loaded;
				}

				throw;
			}
		}
	}

	protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
	{
		foreach (var path in _resolvers.Select(r => r.ResolveUnmanagedDllToPath(unmanagedDllName)).OfType<string>())
			return LoadUnmanagedDllFromPath(path);

		return IntPtr.Zero;
	}

	internal static string? ReadAssemblyName(string path)
	{
		try
		{
			return AssemblyName.GetAssemblyName(path).Name;
		}
		catch (BadImageFormatException)
		{
			return null;
		}
		catch (FileLoadException)
		{
			return null;
		}
	}

	private static HashSet<string> BuildDefaultSharedAssemblies()
		=> new(StringComparer.OrdinalIgnoreCase)
		{
			"EdgeOfPlain.Core",
			"EdgeOfPlain.Client.Api",
			"FixedMathSharp",
			"Zio",
			"Tomlyn",
			"Arch",
			"Arch.LowLevel",
			"Collections.Pooled",
			"EdgeOfPlain.Content.Base",
			"EdgeOfPlain.Net",
			"EdgeOfPlain.Client",
			"LiteNetLib",
			"Linguini.Bundle",
			"Microsoft.Extensions.Logging",
			"Microsoft.Extensions.Logging.Abstractions",
			"SFML.Audio",
			"SFML.Graphics",
			"SFML.System",
			"SFML.Window",
		};
}
