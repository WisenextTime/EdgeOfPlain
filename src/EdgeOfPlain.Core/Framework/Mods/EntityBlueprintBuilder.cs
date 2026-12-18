using System;
using System.Collections.Generic;
using System.Threading;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Core.Framework.Mods;

public sealed class EntityBlueprintBuilder
{
	private static readonly Lock _registrationGate = new();

	private readonly List<Entry> _entries = [];

	internal IReadOnlyList<Entry> Entries => _entries;

	public void Add<T>(T component) where T : unmanaged
	{
		var componentType = Register<T>();
		_entries.Add(new Entry(typeof(T), componentType, (_, entity) => entity.Set(component)));
	}

	public void Add<T>(Func<EntityDef, T> factory) where T : unmanaged
	{
		ArgumentNullException.ThrowIfNull(factory);

		var componentType = Register<T>();
		_entries.Add(new Entry(typeof(T), componentType, (definition, entity) => entity.Set(factory(definition))));
	}

	private static ComponentType Register<T>() where T : unmanaged
	{
		lock (_registrationGate)
		{
			ArrayRegistry.Add<T>();
			return ComponentRegistry.Add<T>();
		}
	}

	internal sealed record Entry(Type Type, ComponentType ComponentType, Action<EntityDef, Entity> Apply);
}
