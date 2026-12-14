using System;
using Arch.Core;
using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Core.Game.Components;

public sealed class EntityBlueprint
{
	private readonly Signature _signature;
	private readonly Action<Entity>[] _appliers;

	internal EntityBlueprint(EntityDef definition, Signature signature, Action<Entity>[] appliers)
	{
		Definition = definition;
		_signature = signature;
		_appliers = appliers;
	}

	public EntityDef Definition { get; }

	public Entity Create(World world)
	{
		ArgumentNullException.ThrowIfNull(world);

		var entity = world.Create(_signature);
		foreach (var apply in _appliers) apply(entity);
		return entity;
	}
}
