using System;
using Arch.Core;
using EdgeOfPlain.Core.Game.Commands;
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
	private ResourceManager _resourceManager = null!;

	public GameWorld(GameMap map) : this(map, WorldKey.Primary)
	{
	}

	public GameWorld(GameMap map, WorldKey key)
		: this(map, key, null)
	{
	}

	internal GameWorld(GameMap map, WorldKey key, ResourceManager? resourceManager)
	{
		Map = map ?? throw new ArgumentNullException(nameof(map));
		if (!key.IsValid) throw new ArgumentOutOfRangeException(nameof(key), key, "World key must be positive.");

		Key = key;
		WorldPathfinding.Create(World, Map);
		Units = UnitRegistry.Create(World);
		_ownsResourceManager = resourceManager is null;
		_resourceManager = resourceManager ?? new ResourceManager(new PlayerTable());
		Resources = WorldResources.Create(World, _resourceManager);
		Dispatcher = new CommandDispatcher(Commands);
		Triggers = new TriggerRuntime(Map.Program);
	}

	public WorldKey Key { get; }

	public GameMap Map { get; private set; }
	public bool IsPaused { get; internal set; }
	public long Tick { get; private set; }
	public TriggerRuntime Triggers { get; private set; }

	public World World { get; private set; } = World.Create();

	public UnitRegistry Units { get; private set; }

	public WorldResources Resources { get; private set; } = null!;

	public CommandBus Commands { get; } = new();

	public CommandDispatcher Dispatcher { get; }

	public WorldPathfinding Pathfinding => WorldPathfinding.TryGet(World)
	                                       ?? throw new InvalidOperationException(
		                                       "World pathfinding is not registered for this world.");

	public QueueWorld QueueView() => new(World, Commands);

	public int RunFrameSystems(Fixed64 delta)
	{
		if (IsPaused) return 0;
		var systems = SystemRegistry.FrameSystems;
		if (systems.Count == 0) return 0;

		foreach (var system in systems) system.Operation(World, delta);

		return systems.Count;
	}

	public int RunQueues()
	{
		if (IsPaused) return 0;
		var queues = SystemRegistry.Queues;
		if (queues.Count == 0) return 0;

		var view = QueueView();
		foreach (var queue in queues) queue.Operation(view);

		return Commands.PendingCount;
	}

	public int ApplyCommands() => IsPaused ? 0 : Dispatcher.ApplyAll(World);

	public UnitId IdOf(EntityHandle handle) => Units.Register(handle.Value);

	public bool TryGetId(EntityHandle handle, out UnitId id) => Units.TryGet(handle.Value, out id);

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
		Resources = state.Resources;
		_resourceManager = state._resourceManager;
		_ownsResourceManager = state._ownsResourceManager;
		Map = state.Map;
		Tick = state.Tick;
		Triggers = state.Triggers;
		Commands.Clear();
		_ownsWorld = true;
		state._ownsWorld = false;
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
		WorldPathfinding.Dispose(World);
		UnitRegistry.Dispose(World);
		WorldResources.Dispose(World);
		World.Dispose();
		GC.SuppressFinalize(this);
	}
}
