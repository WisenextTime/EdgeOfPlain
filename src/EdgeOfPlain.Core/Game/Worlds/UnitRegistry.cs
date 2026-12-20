using System.Collections.Generic;
using System.IO;
using Arch.Core;

namespace EdgeOfPlain.Core.Game.Worlds;

public sealed class UnitRegistry
{
	private readonly Dictionary<UnitId, Entity> _entityById = [];
	private readonly Dictionary<Entity, UnitId> _idByEntity = [];

	public int Count => _entityById.Count;
	internal int LastIssuedId { get; private set; } = UnitId.None;

	internal void Restore(IReadOnlyDictionary<UnitId, Entity> units, int lastIssuedId)
	{
		if (lastIssuedId < 0) throw new InvalidDataException("Invalid unit sequence.");
		Clear();
		foreach (var (id, entity) in units)
		{
			_entityById.Add(id, entity);
			_idByEntity.Add(entity, id);
		}
		LastIssuedId = lastIssuedId;
	}

	public UnitId Register(Entity entity)
	{
		if (_idByEntity.TryGetValue(entity, out var existing)) return existing;

		var id = new UnitId(++LastIssuedId);
		_entityById.Add(id, entity);
		_idByEntity.Add(entity, id);
		return id;
	}

	public void Unregister(Entity entity)
	{
		if (!_idByEntity.Remove(entity, out var id)) return;
		_entityById.Remove(id);
	}

	public bool TryGet(UnitId id, out Entity entity) => _entityById.TryGetValue(id, out entity);

	public bool TryGet(Entity entity, out UnitId id) => _idByEntity.TryGetValue(entity, out id);

	public bool TryResolve(World world, UnitId id, out Entity entity)
	{
		if (!_entityById.TryGetValue(id, out entity)) return false;
		if (world.IsAlive(entity)) return true;

		Unregister(entity);
		entity = default;
		return false;
	}

	internal void Clear()
	{
		_entityById.Clear();
		_idByEntity.Clear();
		LastIssuedId = UnitId.None;
	}
}
