using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using Zio;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class ProjectileBlueprint
{
	private readonly Signature _flightSignature;
	private readonly Signature _beamSignature;
	private readonly Signature _arcSignature;
	private readonly ICompiledProjectileAction[] _actions;

	internal ProjectileBlueprint(
		int id,
		string key,
		ProjectileDef definition,
		ProjectileCatalog catalog,
		int depth,
		UPath? texturePath)
	{
		Id = id;
		Key = key;
		Definition = definition;
		TexturePath = texturePath;

		switch (definition.Delivery)
		{
			case FlightDeliveryDef flight:
				FlightDelivery = flight;
				break;
			case InstantDeliveryDef instant:
				InstantDelivery = instant;
				break;
			case ArcDeliveryDef arc:
				ArcDelivery = arc;
				break;
			default:
				throw new InvalidOperationException(
					$"Projectile '{key}' uses unsupported delivery '{definition.Delivery.GetType().Name}'.");
		}

		List<ICompiledProjectileAction>? actions = null;

		for (var i = 0; i < definition.Traits.Count; i++)
		{
			var trait = definition.Traits[i];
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
					if (!catalog.TryCompileTrait(key, i, trait, depth, out var compiled))
						throw new InvalidOperationException(
							$"Projectile '{key}' uses unsupported trait '{trait.GetType().Name}'.");
					actions ??= [];
					actions.Add(compiled);
					break;
			}
		}

		_actions = actions is null ? [] : [.. actions];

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
		else if (InstantDelivery is not null)
		{
			_beamSignature = new Signature(
				EntityBlueprintBuilder.RegisterComponent<BeamEffectComponent>(),
				EntityBlueprintBuilder.RegisterComponent<SimulationIdComponent>());
		}
		else
		{
			_arcSignature = new Signature(
				EntityBlueprintBuilder.RegisterComponent<ArcEffectComponent>(),
				EntityBlueprintBuilder.RegisterComponent<SimulationIdComponent>());
		}
	}

	public int Id { get; }
	public string Key { get; }
	public ProjectileDef Definition { get; }
	public UPath? TexturePath { get; }
	public bool IsFlight => FlightDelivery is not null;
	public bool IsInstant => InstantDelivery is not null;
	public bool IsArc => ArcDelivery is not null;
	public FlightDeliveryDef? FlightDelivery { get; }
	public InstantDeliveryDef? InstantDelivery { get; }
	public ArcDeliveryDef? ArcDelivery { get; }
	public PierceProjectileTrait? Pierce { get; }
	public AreaDamageProjectileTrait? AreaDamage { get; }
	public IReadOnlyList<ICompiledProjectileAction> Actions => _actions;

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
				$"Projectile '{Key}' uses {Definition.Delivery.GetType().Name} delivery and cannot create a flight entity.");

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
			BaseDirectDamage = Definition.DirectDamage,
			Speed = FlightDelivery.Speed,
			TurnSpeed = FlightDelivery.TurnSpeed,
			RemainingLifetime = FlightDelivery.Lifetime,
			HitRadius = FlightDelivery.HitRadius,
			HomingDelayRemaining = Fixed64.Zero,
			TargetMask = Definition.TargetMask,
			FriendlyFire = Definition.FriendlyFire,
			ExplodeOnExpire = FlightDelivery.ExplodeOnExpire,
			CollideAlongPath = FlightDelivery.CollideAlongPath,
		});

		if (Pierce is not null)
		{
			entity.Set(new PierceComponent
			{
				RemainingHits = Pierce.MaxHits == 0 ? PierceComponent.UnlimitedHits : Pierce.MaxHits,
				DamageFalloff = Pierce.DamageFalloff,
				FalloffMode = Pierce.FalloffMode,
				RehitCooldown = Pierce.RehitCooldown,
				PostHitStraightTime = Pierce.PostHitStraightTime,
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
				$"Projectile '{Key}' uses {Definition.Delivery.GetType().Name} delivery and cannot create a beam effect.");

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

	public Entity? CreateArcEffect(
		World world,
		Vector2d origin,
		Fixed64 rotation,
		Fixed64 radius,
		long simulationId = 0)
	{
		ArgumentNullException.ThrowIfNull(world);
		if (ArcDelivery is null)
			throw new InvalidOperationException(
				$"Projectile '{Key}' uses {Definition.Delivery.GetType().Name} delivery and cannot create an arc effect.");

		if (ArcDelivery.EffectDuration <= Fixed64.Zero) return null;

		var entity = world.Create(_arcSignature);
		entity.Set(new SimulationIdComponent(simulationId));
		entity.Set(new ArcEffectComponent
		{
			ProjectileId = Id,
			Origin = origin,
			Rotation = rotation,
			Radius = radius,
			ArcAngle = ArcDelivery.ArcAngle,
			RemainingDuration = ArcDelivery.EffectDuration,
		});
		return entity;
	}
}

public sealed class ProjectileCatalog
{
	public const int NoneId = 0;
	public const int MaxNestedDepth = 8;

	private readonly Lock _gate = new();
	private readonly List<ProjectileBlueprint> _byId = [];
	private readonly Dictionary<string, int> _idByKey = new(StringComparer.Ordinal);
	private readonly Dictionary<Type, IProjectileTraitCompiler> _traitCompilers = [];
	private Func<string, UPath?>? _activeTextureResolver;

	public ProjectileCatalog()
	{
		RegisterTraitCompiler(new SplitProjectileTraitCompiler());
	}

	public int Count
	{
		get
		{
			lock (_gate) return _byId.Count;
		}
	}

	public void RegisterTraitCompiler(IProjectileTraitCompiler compiler)
	{
		ArgumentNullException.ThrowIfNull(compiler);
		lock (_gate)
		{
			_traitCompilers[compiler.TraitType] = compiler;
		}
	}

	public int Register(string key, ProjectileDef definition, Func<string, UPath?>? textureResolver = null)
		=> RegisterInternal(key, definition, depth: 0, textureResolver);

	internal int RegisterInternal(
		string key,
		ProjectileDef definition,
		int depth,
		Func<string, UPath?>? textureResolver = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(definition);

		if (depth > MaxNestedDepth)
			throw new InvalidOperationException(
				$"Projectile '{key}' exceeded maximum nested depth ({MaxNestedDepth}).");

		lock (_gate)
		{
			if (_idByKey.TryGetValue(key, out var existingId)) return existingId;

			var previousResolver = _activeTextureResolver;
			var effectiveResolver = textureResolver ?? previousResolver;
			_activeTextureResolver = effectiveResolver;

			var id = _byId.Count + 1;
			// Reserve slot before compiling nested traits so id matches deterministic registration order.
			_byId.Add(null!);
			_idByKey.Add(key, id);

			try
			{
				var texturePath = ResolveTexturePath(definition.Texture, effectiveResolver);
				var blueprint = new ProjectileBlueprint(id, key, definition, this, depth, texturePath);
				_byId[id - 1] = blueprint;
				return id;
			}
			catch
			{
				_byId.RemoveAt(_byId.Count - 1);
				_idByKey.Remove(key);
				throw;
			}
			finally
			{
				_activeTextureResolver = previousResolver;
			}
		}
	}

	private static UPath? ResolveTexturePath(string texture, Func<string, UPath?>? resolver)
	{
		if (string.IsNullOrWhiteSpace(texture)) return null;
		if (resolver is not null) return resolver(texture);

		var normalized = texture.Replace('\\', '/').Trim();
		return normalized.StartsWith(FileMountTable.AssetsRoot + "/", StringComparison.Ordinal)
			? new UPath(normalized)
			: new UPath($"{FileMountTable.AssetsRoot}/base/{normalized.TrimStart('/')}");
	}

	internal bool TryCompileTrait(
		string parentKey,
		int traitIndex,
		ProjectileTraitDef trait,
		int depth,
		[NotNullWhen(true)] out ICompiledProjectileAction? action)
	{
		lock (_gate)
		{
			for (var type = trait.GetType(); type is not null; type = type.BaseType)
			{
				if (_traitCompilers.TryGetValue(type, out var compiler))
				{
					action = compiler.Compile(parentKey, traitIndex, trait, this, depth);
					return true;
				}
			}
		}

		action = null;
		return false;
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
