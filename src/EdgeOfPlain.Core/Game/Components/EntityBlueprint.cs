using System;
using Arch.Core;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Components;

public sealed class EntityBlueprint
{
	private readonly Signature _signature;
	private readonly Action<Entity>[] _appliers;
	private readonly Action<EntitySpawnContext>[] _spawnCallbacks;

	internal EntityBlueprint(
		EntityDef definition,
		Signature signature,
		Action<Entity>[] appliers,
		Action<EntitySpawnContext>[]? spawnCallbacks = null)
	{
		Definition = definition;
		_signature = signature;
		_appliers = appliers;
		_spawnCallbacks = spawnCallbacks ?? [];
	}

	public EntityDef Definition { get; }

	public Entity Create(World world)
	{
		ArgumentNullException.ThrowIfNull(world);

		var entity = world.Create(_signature);
		foreach (var apply in _appliers) apply(entity);
		return entity;
	}

	public void InvokeSpawnCallbacks(World world, Entity entity, UnitId unitId)
	{
		ArgumentNullException.ThrowIfNull(world);
		if (_spawnCallbacks.Length == 0) return;

		var context = new EntitySpawnContext(world, entity, unitId, Definition);
		foreach (var callback in _spawnCallbacks) callback(context);
	}
}
