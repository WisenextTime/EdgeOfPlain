using System;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Content.Behaviors.Turrets;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Content.Components.Turrets;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Definitions.Traits;
using EdgeOfPlain.Core.Definitions.Turrets;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.TraitBinders;

public sealed class TurretsTraitBinder : ITraitBinder<TurretsTrait>
{
	static TurretsTraitBinder()
	{
		EntityBlueprintBuilder.RegisterComponent<TurretHostComponent>();
		EntityBlueprintBuilder.RegisterComponent<TurretMountComponent>();
		EntityBlueprintBuilder.RegisterComponent<TurretAimComponent>();
		EntityBlueprintBuilder.RegisterComponent<TurretWeaponComponent>();
		EntityBlueprintBuilder.RegisterComponent<ProjectileComponent>();
		EntityBlueprintBuilder.RegisterComponent<PierceComponent>();
		EntityBlueprintBuilder.RegisterComponent<AreaDamageComponent>();
		EntityBlueprintBuilder.RegisterComponent<BeamEffectComponent>();
	}

	public void Contribute(EntityDef entityDef, TurretsTrait traitDef, EntityBlueprintBuilder components)
	{
		ArgumentNullException.ThrowIfNull(entityDef);
		ArgumentNullException.ThrowIfNull(traitDef);
		ArgumentNullException.ThrowIfNull(components);

		var snapshot = traitDef.Turrets.ToArray();
		components.Add(new TurretHostComponent { Count = snapshot.Length });

		if (snapshot.Length == 0) return;

		var projectileIds = new int[snapshot.Length];
		for (var slot = 0; slot < snapshot.Length; slot++)
		{
			var projectile = snapshot[slot].Projectile;
			projectileIds[slot] = projectile is null
				? ProjectileCatalog.NoneId
				: ProjectileCatalog.Register($"{entityDef.SafeKey}#turret{slot}", projectile);
		}

		components.OnSpawn(context => SpawnTurrets(context, snapshot, projectileIds));
	}

	private static void SpawnTurrets(EntitySpawnContext context, TurretDef[] turrets, int[] projectileIds)
	{
		var world = context.World;
		var parent = context.Entity;
		ref readonly var parentTransform = ref parent.Get<TransformComponent>();

		parent.Set(new TurretHostComponent
		{
			Count = turrets.Length,
			LastSyncedPosition = parentTransform.Position,
			LastSyncedRotation = parentTransform.Rotation,
		});

		var cos = FixedMath.Cos(parentTransform.Rotation);
		var sin = FixedMath.Sin(parentTransform.Rotation);
		var hierarchy = TurretHierarchy.GetOrCreate(world);

		for (var slot = 0; slot < turrets.Length; slot++)
		{
			var def = turrets[slot];
			var localRotation = AngleExtension.Normalize(def.InitialRotation);
			var worldPosition = parentTransform.Position + RotateOffset(def.Offset, cos, sin);
			var worldRotation = AngleExtension.Normalize(parentTransform.Rotation + localRotation);

			var turretEntity = world.Create(
				new TransformComponent
				{
					Position = worldPosition,
					Rotation = worldRotation,
					PreviousPosition = worldPosition,
					PreviousRotation = worldRotation,
				},
				new TurretMountComponent
				{
					Parent = context.UnitId,
					SlotIndex = slot,
					Offset = def.Offset,
					LocalRotation = localRotation,
				},
				new TurretAimComponent
				{
					Target = ProjectileTarget.None,
					Range = def.Range,
					TurnSpeed = def.TurnSpeed,
				},
				new TurretWeaponComponent
				{
					ProjectileId = projectileIds[slot],
					WarmupTime = def.WarmupTime,
					WarmupRemaining = def.WarmupTime,
					DelayTime = def.Delay,
					DelayRemaining = Fixed64.Zero,
				});

			hierarchy.Attach(world, parent, turretEntity);
		}
	}

	internal static Vector2d RotateOffset(Vector2d offset, Fixed64 cos, Fixed64 sin)
		=> new(offset.X * cos - offset.Y * sin, offset.X * sin + offset.Y * cos);
}
