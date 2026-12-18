using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Content.Behaviors.Turrets;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Content.Components.Turrets;
using EdgeOfPlain.Core.Content.TraitBinders;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Behaviors.Systems;

public sealed class TurretTransformSystem : IFrameSystem
{
	private static readonly QueryDescription _hostQuery =
		new QueryDescription().WithAll<TransformComponent, TurretHostComponent>();

	private static readonly QueryDescription _turretQuery =
		new QueryDescription().WithAll<TurretMountComponent>();

	public void Operation(World world, Fixed64 delta)
	{
		var hostCount = world.CountEntities(in _hostQuery);
		if (hostCount == 0 &&
		    TurretHierarchy.TryGet(world) is null &&
		    world.CountEntities(in _turretQuery) == 0)
			return;

		var hierarchy = TurretHierarchy.GetOrCreate(world);
		var aliveHostsWithTurrets = 0;

		if (hostCount > 0)
		{
			world.Query(in _hostQuery,
				(Entity parent, ref TransformComponent parentTransform, ref TurretHostComponent host) =>
				{
					if (host.Count <= 0) return;
					aliveHostsWithTurrets++;

					if (parentTransform.Position == host.LastSyncedPosition &&
					    parentTransform.Rotation == host.LastSyncedRotation)
						return;

					host.LastSyncedPosition = parentTransform.Position;
					host.LastSyncedRotation = parentTransform.Rotation;

					var children = hierarchy.GetChildrenMutable(world, parent);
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
							parentTransform.Position + TurretsTraitBinder.RotateOffset(mount.Offset, cos, sin);
						turretTransform.Rotation =
							AngleExtension.Normalize(parentTransform.Rotation + mount.LocalRotation);
					}
				});
		}

		hierarchy.PruneOrphansAndDeadParents(world, aliveHostsWithTurrets);
	}
}
