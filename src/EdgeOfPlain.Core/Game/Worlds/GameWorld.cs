using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Resources;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Triggers;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Worlds;

public class GameWorld : IDisposable
{
	private bool _ownsWorld = true;
	private bool _ownsResourceManager;
	private ResourceManager _resourceManager;
	private Dictionary<Type, object> _services = [];
	private readonly List<(object Key, IFrameSystem System)> _frameSystems = [];
	private int _frameSystemsVersion = -1;

	public GameWorld(GameMap map, GameContent content)
		: this(map, content, WorldKey.Primary, null, WorldRandomSeed.Default)
	{
	}

	public GameWorld(GameMap map, GameContent content, WorldRandomSeed randomSeed)
		: this(map, content, WorldKey.Primary, null, randomSeed)
	{
	}

	public GameWorld(GameMap map, GameContent content, WorldKey key)
		: this(map, content, key, null, WorldRandomSeed.Default)
	{
	}

	public GameWorld(GameMap map, GameContent content, WorldKey key, WorldRandomSeed randomSeed)
		: this(map, content, key, null, randomSeed)
	{
	}

	internal GameWorld(GameMap map, GameContent content, WorldKey key, ResourceManager? resourceManager,
		WorldRandomSeed? randomSeed = null)
	{
		Map = map ?? throw new ArgumentNullException(nameof(map));
		Content = content ?? throw new ArgumentNullException(nameof(content));
		if (!key.IsValid) throw new ArgumentOutOfRangeException(nameof(key), key, "World key must be positive.");

		Key = key;
		Pathfinding = new WorldPathfinding(Map);
		Units = new UnitRegistry();
		_ownsResourceManager = resourceManager is null;
		_resourceManager = resourceManager ?? new ResourceManager(new PlayerTable());
		Resources = new WorldResources(_resourceManager);
		Dispatcher = new CommandDispatcher(Commands);
		Triggers = new TriggerRuntime(Map.Program);
		Random = new WorldRandom(randomSeed ?? WorldRandomSeed.Default);

		RegisterService(Pathfinding);
		RegisterService(Units);
		RegisterService(Resources);
		RegisterService(Triggers);
		RegisterService(Random);
	}

	public WorldKey Key { get; }

	public GameContent Content { get; }

	public GameMap Map { get; private set; }
	public MatchRules Rules { get; internal set; } = MatchRules.Default;
	public bool IsPaused { get; internal set; }
	public long Tick { get; private set; }
	public long LastSimulationId { get; private set; }
	public TriggerRuntime Triggers { get; private set; }

	public WorldRandom Random { get; private set; }

	public World World { get; private set; } = World.Create();

	public UnitRegistry Units { get; private set; }

	public PlayerTable Players => _resourceManager.Players;

	public WorldResources Resources { get; private set; }

	public CommandBus Commands { get; } = new();

	public CommandDispatcher Dispatcher { get; }

	public WorldPathfinding Pathfinding { get; private set; }

	public void RegisterService<T>(T service) where T : class
	{
		ArgumentNullException.ThrowIfNull(service);
		_services[typeof(T)] = service;
	}

	public T GetService<T>() where T : class
		=> _services.TryGetValue(typeof(T), out var service)
			? (T)service
			: throw new InvalidOperationException($"World service '{typeof(T).FullName}' is not registered.");

	public bool TryGetService<T>([NotNullWhen(true)] out T? service) where T : class
	{
		if (_services.TryGetValue(typeof(T), out var found))
		{
			service = (T)found;
			return true;
		}

		service = null;
		return false;
	}

	public T GetOrAddService<T>(Func<GameWorld, T> factory) where T : class
	{
		ArgumentNullException.ThrowIfNull(factory);
		if (_services.TryGetValue(typeof(T), out var existing)) return (T)existing;

		var created = factory(this);
		ArgumentNullException.ThrowIfNull(created);
		_services.Add(typeof(T), created);
		return created;
	}

	internal IEnumerable<object> Services => _services.Values;

	public Entity SpawnEntity(EntityDef definition, in TransformComponent transform, int ownerPlayerId = 0)
	{
		ArgumentNullException.ThrowIfNull(definition);
		var blueprint = Content.Blueprints.GetBlueprint(definition);
		var entity = blueprint.Create(World);
		entity.Set(transform);
		entity.Set(new OwnerComponent(ownerPlayerId));
		var unitId = Units.Register(entity);
		blueprint.InvokeSpawnCallbacks(this, entity, unitId);

		var listeners = Content.Systems.LifecycleListeners;
		if (listeners.Count > 0)
		{
			var context = new EntitySpawnContext(this, entity, unitId, definition);
			for (var i = 0; i < listeners.Count; i++)
				listeners[i].OnEntitySpawned(in context);
		}

		return entity;
	}

	public bool DestroyEntity(Entity entity)
	{
		if (!World.IsAlive(entity)) return false;

		Units.TryGet(entity, out var unitId);
		var listeners = Content.Systems.LifecycleListeners;
		for (var i = 0; i < listeners.Count; i++)
			listeners[i].OnEntityDestroying(this, entity, unitId);

		var handle = new EntityHandle(entity);
		Pathfinding.Occupancy.Remove(handle);
		Pathfinding.ClearPath(handle);
		Units.Unregister(entity);
		World.Destroy(entity);
		return true;
	}

	public QueueWorld QueueView() => new(this);

	public int RunFrameSystems(Fixed64 delta)
	{
		if (IsPaused) return 0;
		SyncFrameSystems();
		if (_frameSystems.Count == 0) return 0;

		for (var i = 0; i < _frameSystems.Count; i++)
			_frameSystems[i].System.Operation(this, delta);

		return _frameSystems.Count;
	}

	private void SyncFrameSystems()
	{
		var version = Content.Systems.Version;
		if (_frameSystemsVersion == version) return;

		var entries = Content.Systems.FrameSystemEntries;
		if (_frameSystems.Count == entries.Count)
		{
			var matches = true;
			for (var i = 0; i < entries.Count; i++)
			{
				if (!ReferenceEquals(_frameSystems[i].Key, entries[i].Key))
				{
					matches = false;
					break;
				}
			}

			if (matches)
			{
				_frameSystemsVersion = version;
				return;
			}
		}

		var existing = new Dictionary<object, IFrameSystem>(_frameSystems.Count, ReferenceEqualityComparer.Instance);
		foreach (var (key, system) in _frameSystems) existing[key] = system;
		_frameSystems.Clear();

		for (var i = 0; i < entries.Count; i++)
		{
			var entry = entries[i];
			var instance = existing.TryGetValue(entry.Key, out var cached) ? cached : entry.Factory(this);
			_frameSystems.Add((entry.Key, instance));
		}

		_frameSystemsVersion = version;
	}

	public int RunQueues()
	{
		if (IsPaused) return 0;
		var queues = Content.Systems.Queues;
		if (queues.Count == 0) return 0;

		var view = QueueView();
		foreach (var queue in queues) queue.Operation(view);

		return Commands.PendingCount;
	}

	public int ApplyCommands() => IsPaused ? 0 : Dispatcher.ApplyAll(this);

	public UnitId IdOf(EntityHandle handle) => Units.Register(handle.Value);

	public bool TryGetId(EntityHandle handle, out UnitId id) => Units.TryGet(handle.Value, out id);

	public long AllocateSimulationId() => ++LastSimulationId;

	public bool TryGetStableId(Entity entity, out StableEntityId stableId)
	{
		if (Units.TryGet(entity, out var unitId))
		{
			stableId = StableEntityId.FromUnit(unitId);
			return true;
		}

		if (World.IsAlive(entity) && entity.TryGet<SimulationIdComponent>(out var simulationId) && simulationId.Id > 0)
		{
			stableId = StableEntityId.FromSimulation(simulationId.Id);
			return true;
		}

		stableId = StableEntityId.None;
		return false;
	}

	public bool TryResolve(UnitId id, out EntityHandle handle)
	{
		if (Units.TryResolve(World, id, out var entity))
		{
			handle = new EntityHandle(entity);
			return true;
		}

		handle = default;
		return false;
	}

	public UnitGroup Select(params EntityHandle[] handles)
	{
		var ids = new UnitId[handles.Length];
		for (var i = 0; i < handles.Length; i++) ids[i] = Units.Register(handles[i].Value);
		return new UnitGroup(ids);
	}

	public int CollectEntities(in QueryDescription description, Span<EntityHandle> destination)
	{
		var count = World.CountEntities(in description);
		if (count == 0) return 0;

		var entities = count <= 256 ? stackalloc Entity[count] : new Entity[count];
		World.GetEntities(in description, entities);

		var copy = Math.Min(count, destination.Length);
		for (var i = 0; i < copy; i++)
		{
			destination[i] = new EntityHandle(entities[i]);
		}

		return count;
	}

	public int Step(Fixed64 delta)
	{
		if (IsPaused) return 0;
		RunFrameSystems(delta);
		Tick++;
		Triggers.Step(this);
		RunQueues();
		var applied = ApplyCommands();
		Resources.Settle();
		if (_ownsResourceManager) _resourceManager.Settle();
		return applied;
	}

	public int Step() => Step(Fixed64.Zero);

	internal void Adopt(GameWorld state)
	{
		Dispose();
		World = state.World;
		Units = state.Units;
		Pathfinding = state.Pathfinding;
		Resources = state.Resources;
		_resourceManager = state._resourceManager;
		_ownsResourceManager = state._ownsResourceManager;
		_services = state._services;
		state._services = [];
		Map = state.Map;
		Rules = state.Rules;
		Tick = state.Tick;
		LastSimulationId = state.LastSimulationId;
		Triggers = state.Triggers;
		Random = state.Random;
		Commands.Clear();
		_frameSystems.Clear();
		_frameSystemsVersion = -1;
		_ownsWorld = true;
		state._ownsWorld = false;
	}

	internal void RestoreSimulationState(long tick)
		=> RestoreSimulationState(tick, LastSimulationId);

	internal void RestoreSimulationState(long tick, long lastSimulationId)
	{
		if (tick < 0) throw new ArgumentOutOfRangeException(nameof(tick), tick, "Tick must be non-negative.");
		if (lastSimulationId < 0)
			throw new ArgumentOutOfRangeException(nameof(lastSimulationId), lastSimulationId, "Simulation id sequence must be non-negative.");
		Tick = tick;
		LastSimulationId = lastSimulationId;
	}

	internal void RestoreSimulationState(long tick, TriggerRuntimeState triggerState)
	{
		if (tick < 0) throw new ArgumentOutOfRangeException(nameof(tick), tick, "Tick must be non-negative.");
		Triggers.RestoreState(triggerState);
		Tick = tick;
	}

	public void Dispose()
	{
		if (!_ownsWorld) return;
		_ownsWorld = false;
		foreach (var service in _services.Values)
		{
			if (service is IDisposable disposable) disposable.Dispose();
		}
		_services.Clear();
		_frameSystems.Clear();
		_frameSystemsVersion = -1;
		World.Dispose();
		GC.SuppressFinalize(this);
	}
}
