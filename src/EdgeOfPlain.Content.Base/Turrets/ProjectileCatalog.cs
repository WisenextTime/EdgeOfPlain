using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class ProjectileBlueprint
{
	private readonly Signature _flightSignature;
	private readonly Signature _beamSignature;

	internal ProjectileBlueprint(int id, string key, ProjectileDef definition)
	{
		Id = id;
		Key = key;
		Definition = definition;

		switch (definition.Delivery)
		{
			case FlightDeliveryDef flight:
				FlightDelivery = flight;
				break;
			case InstantDeliveryDef instant:
				InstantDelivery = instant;
				break;
			default:
				throw new InvalidOperationException(
					$"Projectile '{key}' uses unsupported delivery '{definition.Delivery.GetType().Name}'.");
		}

		foreach (var trait in definition.Traits)
		{
			switch (trait)
			{
				case PierceProjectileTrait pierce:
					if (Pierce is not null)
						throw new InvalidOperationException(
							$"Projectile '{key}' defines duplicate '{nameof(PierceProjectileTrait)}'.");
					Pierce = pierce;
					break;
				case AreaDamageProjectileTrait areaDamage:
					if (AreaDamage is not null)
						throw new InvalidOperationException(
							$"Projectile '{key}' defines duplicate '{nameof(AreaDamageProjectileTrait)}'.");
					AreaDamage = areaDamage;
					break;
				default:
					throw new InvalidOperationException(
						$"Projectile '{key}' uses unsupported trait '{trait.GetType().Name}'.");
			}
		}

		if (FlightDelivery is not null)
		{
			var types = new List<ComponentType>(6)
			{
				EntityBlueprintBuilder.RegisterComponent<TransformComponent>(),
				EntityBlueprintBuilder.RegisterComponent<OwnerComponent>(),
				EntityBlueprintBuilder.RegisterComponent<ProjectileComponent>(),
				EntityBlueprintBuilder.RegisterComponent<SimulationIdComponent>(),
			};
			if (Pierce is not null) types.Add(EntityBlueprintBuilder.RegisterComponent<PierceComponent>());
			if (AreaDamage is not null) types.Add(EntityBlueprintBuilder.RegisterComponent<AreaDamageComponent>());
			_flightSignature = new Signature([.. types]);
		}
		else
		{
			_beamSignature = new Signature(
				EntityBlueprintBuilder.RegisterComponent<BeamEffectComponent>(),
				EntityBlueprintBuilder.RegisterComponent<SimulationIdComponent>());
		}
	}

	public int Id { get; }
	public string Key { get; }
	public ProjectileDef Definition { get; }
	public bool IsInstant => InstantDelivery is not null;
	public FlightDeliveryDef? FlightDelivery { get; }
	public InstantDeliveryDef? InstantDelivery { get; }
	public PierceProjectileTrait? Pierce { get; }
	public AreaDamageProjectileTrait? AreaDamage { get; }

	public Entity CreateFlightEntity(
		World world,
		Vector2d position,
		Fixed64 rotation,
		int ownerPlayerId,
		UnitId sourceUnitId,
		ProjectileTarget target,
		long simulationId = 0)
	{
		ArgumentNullException.ThrowIfNull(world);
		if (FlightDelivery is null)
			throw new InvalidOperationException(
				$"Projectile '{Key}' uses instant delivery and cannot create a flight entity.");

		var entity = world.Create(_flightSignature);
		entity.Set(new SimulationIdComponent(simulationId));
		entity.Set(new TransformComponent
		{
			Position = position,
			Rotation = rotation,
			PreviousPosition = position,
			PreviousRotation = rotation,
		});
		entity.Set(new OwnerComponent(ownerPlayerId));
		entity.Set(new ProjectileComponent
		{
			Source = sourceUnitId,
			ProjectileId = Id,
			Target = target,
			DirectDamage = Definition.DirectDamage,
			Speed = FlightDelivery.Speed,
			TurnSpeed = FlightDelivery.TurnSpeed,
			RemainingLifetime = FlightDelivery.Lifetime,
			HitRadius = FlightDelivery.HitRadius,
			TargetMask = Definition.TargetMask,
		});

		if (Pierce is not null)
		{
			entity.Set(new PierceComponent
			{
				RemainingHits = Pierce.MaxHits == 0 ? PierceComponent.UnlimitedHits : Pierce.MaxHits,
				DamageFalloff = Pierce.DamageFalloff,
			});
		}

		if (AreaDamage is not null)
		{
			entity.Set(new AreaDamageComponent
			{
				Damage = AreaDamage.Damage,
				Radius = AreaDamage.Radius,
				EdgeDamageRatio = AreaDamage.EdgeDamageRatio,
				FriendlyFire = AreaDamage.FriendlyFire,
				ExcludeDirectTarget = AreaDamage.ExcludeDirectTarget,
			});
		}

		return entity;
	}

	public Entity? CreateBeamEffect(World world, Vector2d start, Vector2d end, long simulationId = 0)
	{
		ArgumentNullException.ThrowIfNull(world);
		if (InstantDelivery is null)
			throw new InvalidOperationException(
				$"Projectile '{Key}' uses flight delivery and cannot create a beam effect.");

		if (InstantDelivery.BeamDuration <= Fixed64.Zero) return null;

		var entity = world.Create(_beamSignature);
		entity.Set(new SimulationIdComponent(simulationId));
		entity.Set(new BeamEffectComponent
		{
			ProjectileId = Id,
			Start = start,
			End = end,
			RemainingDuration = InstantDelivery.BeamDuration,
		});
		return entity;
	}
}

public sealed class ProjectileCatalog
{
	public const int NoneId = 0;

	private readonly Lock _gate = new();
	private readonly List<ProjectileBlueprint> _byId = [];
	private readonly Dictionary<string, int> _idByKey = new(StringComparer.Ordinal);

	public int Count
	{
		get
		{
			lock (_gate) return _byId.Count;
		}
	}

	public int Register(string key, ProjectileDef definition)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(definition);

		lock (_gate)
		{
			if (_idByKey.TryGetValue(key, out var existingId)) return existingId;

			var id = _byId.Count + 1;
			var blueprint = new ProjectileBlueprint(id, key, definition);
			_byId.Add(blueprint);
			_idByKey.Add(key, id);
			return id;
		}
	}

	public ProjectileBlueprint Get(int id)
	{
		if (TryGet(id, out var blueprint)) return blueprint;

		throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown projectile blueprint id.");
	}

	public bool TryGet(int id, [NotNullWhen(true)] out ProjectileBlueprint? blueprint)
	{
		lock (_gate)
		{
			var index = id - 1;
			if ((uint)index < (uint)_byId.Count)
			{
				blueprint = _byId[index];
				return true;
			}

			blueprint = null;
			return false;
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			_byId.Clear();
			_idByKey.Clear();
		}
	}
}
