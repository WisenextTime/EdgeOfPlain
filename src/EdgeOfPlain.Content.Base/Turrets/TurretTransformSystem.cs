using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class TurretTransformSystem : IFrameSystem
{
	private static readonly QueryDescription _hostQuery =
		new QueryDescription().WithAll<TransformComponent, TurretHostComponent>();

	private static readonly QueryDescription _turretQuery =
		new QueryDescription().WithAll<TurretMountComponent>();

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		var world = gameWorld.World;
		var hostCount = world.CountEntities(in _hostQuery);
		if (hostCount == 0 &&
		    TurretHierarchy.TryGet(gameWorld) is null &&
		    world.CountEntities(in _turretQuery) == 0)
			return;

		var hierarchy = TurretHierarchy.GetOrCreate(gameWorld);
		var aliveHostsWithTurrets = 0;

		if (hostCount > 0)
		{
			var forEach = new SyncTurretHostForEach(gameWorld, world, hierarchy);
			world.InlineEntityQuery<SyncTurretHostForEach, TransformComponent, TurretHostComponent>(
				in _hostQuery, ref forEach);
			aliveHostsWithTurrets = forEach.AliveHostsWithTurrets;
		}

		hierarchy.PruneOrphansAndDeadParents(gameWorld, aliveHostsWithTurrets);
	}

	private struct SyncTurretHostForEach(GameWorld gameWorld, World world, TurretHierarchy hierarchy)
		: IForEachWithEntity<TransformComponent, TurretHostComponent>
	{
		public int AliveHostsWithTurrets;

		public void Update(Entity parent, ref TransformComponent parentTransform, ref TurretHostComponent host)
		{
			if (host.Count <= 0) return;
			AliveHostsWithTurrets++;

			if (parentTransform.Position == host.LastSyncedPosition &&
			    parentTransform.Rotation == host.LastSyncedRotation)
				return;

			host.LastSyncedPosition = parentTransform.Position;
			host.LastSyncedRotation = parentTransform.Rotation;

			var children = hierarchy.GetChildrenMutable(gameWorld, parent);
			if (children is null || children.Count == 0)
			{
				host.Count = 0;
				return;
			}

			var cos = FixedMath.Cos(parentTransform.Rotation);
			var sin = FixedMath.Sin(parentTransform.Rotation);

			for (var i = children.Count - 1; i >= 0; i--)
			{
				var child = children[i];
				if (!world.IsAlive(child) || !child.Has<TurretMountComponent>() || !child.Has<TransformComponent>())
				{
					hierarchy.RemoveDeadChildAt(parent, children, i);
					if (host.Count > 0) host.Count--;
					continue;
				}

				ref readonly var mount = ref child.Get<TurretMountComponent>();
				ref var turretTransform = ref child.Get<TransformComponent>();
				turretTransform.Position =
					parentTransform.Position + mount.Offset.Rotate(cos, sin);
				turretTransform.Rotation =
					AngleExtension.Normalize(parentTransform.Rotation + mount.LocalRotation);
			}
		}
	}
}
