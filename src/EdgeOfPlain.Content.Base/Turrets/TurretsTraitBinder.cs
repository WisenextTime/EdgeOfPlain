using System;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;
using Zio;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class TurretsTraitBinder : ITraitBinder<TurretsTrait>
{
	private readonly ProjectileCatalog _projectiles;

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
		EntityBlueprintBuilder.RegisterComponent<ArcEffectComponent>();
		EntityBlueprintBuilder.RegisterComponent<SimulationIdComponent>();
	}

	public TurretsTraitBinder(ProjectileCatalog projectiles)
	{
		_projectiles = projectiles ?? throw new ArgumentNullException(nameof(projectiles));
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
		Func<string, UPath?> resolveTexture = path => ResolveEntityResource(entityDef, path);
		for (var slot = 0; slot < snapshot.Length; slot++)
		{
			var projectile = snapshot[slot].Projectile;
			projectileIds[slot] = projectile is null
				? ProjectileCatalog.NoneId
				: _projectiles.Register($"{entityDef.SafeKey}#turret{slot}", projectile, resolveTexture);
		}

		components.OnSpawn(context => SpawnTurrets(context, snapshot, projectileIds));
	}

	private static UPath? ResolveEntityResource(EntityDef entityDef, string path)
	{
		if (string.IsNullOrWhiteSpace(path)) return null;

		try
		{
			return entityDef.ResolveResourcePath(path);
		}
		catch (InvalidOperationException)
		{
			var normalized = path.Replace('\\', '/').Trim();
			return normalized.StartsWith(FileMountTable.AssetsRoot + "/", StringComparison.Ordinal)
				? new UPath(normalized)
				: new UPath($"{FileMountTable.AssetsRoot}/base/{normalized.TrimStart('/')}");
		}
	}

	private static void SpawnTurrets(EntitySpawnContext context, TurretDef[] turrets, int[] projectileIds)
	{
		var gameWorld = context.World;
		var world = gameWorld.World;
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
		var hierarchy = TurretHierarchy.GetOrCreate(gameWorld);

		for (var slot = 0; slot < turrets.Length; slot++)
		{
			var def = turrets[slot];
			var localRotation = AngleExtension.Normalize(def.InitialRotation);
			var worldPosition = parentTransform.Position + def.Offset.Rotate(cos, sin);
			var worldRotation = AngleExtension.Normalize(parentTransform.Rotation + localRotation);

			var turretEntity = world.Create(
				new SimulationIdComponent(gameWorld.AllocateSimulationId()),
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
					LockToHost = def.LockToHost,
				},
				new TurretWeaponComponent
				{
					ProjectileId = projectileIds[slot],
					MuzzleOffset = def.MuzzleOffset,
					WarmupTime = def.WarmupTime,
					WarmupRemaining = def.WarmupTime,
					DelayTime = def.Delay,
					DelayRemaining = Fixed64.Zero,
					CanFireWhileMoving = def.CanFireWhileMoving,
				});

			hierarchy.Attach(gameWorld, parent, turretEntity);
		}
	}
}
