using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Logging;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Core.Mods.Loading;

internal sealed class ModAssemblyRegistry
{
	private readonly Lock _gate = new();
	private readonly Dictionary<string, ModAssemblyLoadContext> _owners = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, ModAssemblyLoadContext> _contexts = new(StringComparer.Ordinal);

	public void Add(ModAssemblyLoadContext context, LocalizationStore? localization = null)
	{
		ArgumentNullException.ThrowIfNull(context);
		var loc = localization ?? LocalizationStore.DefaultFallback;

		lock(_gate)
		{
			_contexts[context.ModId] = context;

			foreach (var name in context.AssemblyNames)
			{
				if (_owners.TryGetValue(name, out var existing))
				{
					if (ReferenceEquals(existing, context)) continue;

					LogUtils.Logger(typeof(ModAssemblyRegistry)).LogWarning(
						"{Warning}", loc.GetMessage("warning-mod-duplicate-assembly",
							("assembly", name), ("existing", existing.ModId), ("mod", context.ModId)));
					continue;
				}

				_owners[name] = context;
			}
		}
	}

	public void Remove(ModAssemblyLoadContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		lock(_gate)
		{
			foreach (var name in context.AssemblyNames.ToArray())
			{
				if (_owners.TryGetValue(name, out var owner) && ReferenceEquals(owner, context))
					_owners.Remove(name);
			}

			if (_contexts.TryGetValue(context.ModId, out var registered) && ReferenceEquals(registered, context))
				_contexts.Remove(context.ModId);
		}
	}

	public bool TryGetOwner(string assemblyName, ModAssemblyLoadContext? requester, out ModAssemblyLoadContext provider)
	{
		lock(_gate)
		{
			if (_owners.TryGetValue(assemblyName, out var owner) && !ReferenceEquals(owner, requester))
			{
				provider = owner;
				return true;
			}
		}

		provider = null!;
		return false;
	}

	public bool TryGetContext(string modId, out ModAssemblyLoadContext context)
	{
		lock(_gate) return _contexts.TryGetValue(modId, out context!);
	}

	public void Clear()
	{
		lock(_gate)
		{
			_owners.Clear();
			_contexts.Clear();
		}
	}
}
