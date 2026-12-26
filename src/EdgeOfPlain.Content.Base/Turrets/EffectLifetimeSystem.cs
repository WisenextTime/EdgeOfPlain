using System;
using System.Collections.Generic;
using Arch.Core;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class EffectLifetimeSystem : IFrameSystem
{
	private static readonly QueryDescription _beamQuery =
		new QueryDescription().WithAll<BeamEffectComponent>();

	private static readonly QueryDescription _arcQuery =
		new QueryDescription().WithAll<ArcEffectComponent>();

	private readonly List<Entity> _expired = [];

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		if (delta <= Fixed64.Zero) return;

		var world = gameWorld.World;

		_expired.Clear();
		world.Query(in _beamQuery, (Entity entity, ref BeamEffectComponent beam) =>
		{
			beam.RemainingDuration -= delta;
			if (beam.RemainingDuration <= Fixed64.Zero)
				_expired.Add(entity);
		});
		for (var i = 0; i < _expired.Count; i++)
			if (world.IsAlive(_expired[i]))
				world.Destroy(_expired[i]);

		_expired.Clear();
		world.Query(in _arcQuery, (Entity entity, ref ArcEffectComponent arc) =>
		{
			arc.RemainingDuration -= delta;
			if (arc.RemainingDuration <= Fixed64.Zero)
				_expired.Add(entity);
		});
		for (var i = 0; i < _expired.Count; i++)
			if (world.IsAlive(_expired[i]))
				world.Destroy(_expired[i]);
	}
}
