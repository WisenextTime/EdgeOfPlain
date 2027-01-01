using System;
using System.Collections.Generic;
using System.Threading;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Blueprints;

public readonly struct EntitySpawnContext(GameWorld world, Entity entity, UnitId unitId, EntityDef definition)
{
	public GameWorld World { get; } = world;
	public Entity Entity { get; } = entity;
	public UnitId UnitId { get; } = unitId;
	public EntityDef Definition { get; } = definition;
}

public sealed class EntityBlueprintBuilder
{
	private static readonly Lock _registrationGate = new();

	private readonly List<Entry> _entries = [];
	private readonly List<Action<EntitySpawnContext>> _spawnCallbacks = [];

	internal IReadOnlyList<Entry> Entries => _entries;

	internal IReadOnlyList<Action<EntitySpawnContext>> SpawnCallbacks => _spawnCallbacks;

	public void Add<T>(T component) where T : unmanaged
	{
		var componentType = RegisterComponent<T>();
		_entries.Add(new Entry(typeof(T), componentType, (_, entity) => entity.Set(component)));
	}

	public void Add<T>(Func<EntityDef, T> factory) where T : unmanaged
	{
		ArgumentNullException.ThrowIfNull(factory);

		var componentType = RegisterComponent<T>();
		_entries.Add(new Entry(typeof(T), componentType, (definition, entity) => entity.Set(factory(definition))));
	}

	public void Replace<T>(T component) where T : unmanaged
	{
		var componentType = RegisterComponent<T>();
		var entry = new Entry(typeof(T), componentType, (_, entity) => entity.Set(component));
		for (var i = 0; i < _entries.Count; i++)
		{
			if (_entries[i].Type == typeof(T))
			{
				_entries[i] = entry;
				return;
			}
		}

		_entries.Add(entry);
	}

	public void OnSpawn(Action<EntitySpawnContext> callback)
	{
		ArgumentNullException.ThrowIfNull(callback);
		_spawnCallbacks.Add(callback);
	}

	public static ComponentType RegisterComponent<T>() where T : unmanaged
	{
		lock (_registrationGate)
		{
			ArrayRegistry.Add<T>();
			return ComponentRegistry.Add<T>();
		}
	}

	internal sealed record Entry(Type Type, ComponentType ComponentType, Action<EntityDef, Entity> Apply);
}
