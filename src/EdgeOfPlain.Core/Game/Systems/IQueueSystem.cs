using System;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Systems;

public interface IQueueSystem
{
	void Operation(QueueWorld world);
}

public readonly struct QueueWorld
{
	private readonly GameWorld _gameWorld;

	internal QueueWorld(GameWorld gameWorld)
	{
		_gameWorld = gameWorld;
	}

	public GameWorld GameWorld => _gameWorld;

	public int Count => _gameWorld.World.Size;

	public int Capacity => _gameWorld.World.Capacity;

	public void Enqueue<TCommand>(in TCommand command) where TCommand : struct, ICommand =>
		_gameWorld.Commands.Enqueue(in command);

	public bool TryGetId(in EntityHandle handle, out UnitId id) =>
		_gameWorld.Units.TryGet(handle.Value, out id);

	public static bool IsAlive(in EntityHandle handle)
	{
		var entity = handle.Value;
		return entity.IsAlive();
	}

	public static bool Has<T>(in EntityHandle handle) where T : struct
	{
		var entity = handle.Value;
		return entity.Has<T>();
	}

	public static T Get<T>(in EntityHandle handle) where T : struct
	{
		var entity = handle.Value;
		return entity.Get<T>();
	}

	public static bool TryGet<T>(in EntityHandle handle, out T value) where T : struct
	{
		var entity = handle.Value;
		return entity.TryGet(out value);
	}

	public void Query<T0>(in QueryDescription description, QueryAction<T0> action) where T0 : struct =>
		_gameWorld.World.Query(in description, (Entity entity, ref T0 c0) => action(new EntityHandle(entity), in c0));

	public void Query<T0, T1>(in QueryDescription description, QueryAction<T0, T1> action)
		where T0 : struct
		where T1 : struct =>
		_gameWorld.World.Query(in description,
			(Entity entity, ref T0 c0, ref T1 c1) => action(new EntityHandle(entity), in c0, in c1));

	public void Query<TForEach, T0>(in QueryDescription description, ref TForEach forEach)
		where TForEach : struct, IForEachWithEntity<T0>
		where T0 : struct =>
		_gameWorld.World.InlineEntityQuery<TForEach, T0>(in description, ref forEach);

	public void Query<TForEach, T0, T1>(in QueryDescription description, ref TForEach forEach)
		where TForEach : struct, IForEachWithEntity<T0, T1>
		where T0 : struct
		where T1 : struct =>
		_gameWorld.World.InlineEntityQuery<TForEach, T0, T1>(in description, ref forEach);

	public int CountEntities(in QueryDescription description) => _gameWorld.World.CountEntities(in description);

	public int CollectEntities(in QueryDescription description, Span<EntityHandle> destination)
	{
		var count = _gameWorld.World.CountEntities(in description);
		if (count == 0) return 0;

		Span<Entity> entities = count <= 256 ? stackalloc Entity[count] : new Entity[count];
		_gameWorld.World.GetEntities(in description, entities);

		var copy = Math.Min(count, destination.Length);
		for (var i = 0; i < copy; i++) destination[i] = new EntityHandle(entities[i]);
		return count;
	}
}

public delegate void QueryAction<T0>(in EntityHandle entity, in T0 c0) where T0 : struct;

public delegate void QueryAction<T0, T1>(in EntityHandle entity, in T0 c0, in T1 c1)
	where T0 : struct
	where T1 : struct;
