using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Arch.Core;
using EdgeOfPlain.Core.Content.Behaviors.Turrets;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;

namespace EdgeOfPlain.Core.Game.Components;

public static class BlueprintManager
{
	private sealed record PendingBinder(Type TraitType, TraitBinderAdapter Adapter, string Owner);

	private abstract class TraitBinderAdapter
	{
		public abstract void Contribute(EntityDef definition, TraitDef trait, EntityBlueprintBuilder components);
	}

	private sealed class TraitBinderAdapter<TTrait>(ITraitBinder<TTrait> binder) : TraitBinderAdapter
		where TTrait : TraitDef
	{
		public override void Contribute(EntityDef definition, TraitDef trait, EntityBlueprintBuilder components)
			=> binder.Contribute(definition, (TTrait)trait, components);
	}

	private sealed record GlobalComponentContribution(Action<EntityBlueprintBuilder> Contribute, string Owner);

	private sealed record GlobalTraitContribution(TraitDef Trait, string Owner);

	private static readonly Dictionary<Type, PendingBinder> _pending = [];
	private static readonly Dictionary<Type, TraitBinderAdapter> _binders = [];
	private static readonly Dictionary<Type, GlobalComponentContribution> _pendingGlobalComponents = [];
	private static readonly Dictionary<Type, GlobalComponentContribution> _globalComponents = [];
	private static readonly Dictionary<Type, GlobalTraitContribution> _pendingGlobalTraits = [];
	private static readonly Dictionary<Type, GlobalTraitContribution> _globalTraits = [];
	private static readonly Dictionary<EntityDef, EntityBlueprint> _blueprints = new(ReferenceEqualityComparer.Instance);
	private static readonly Lock _blueprintGate = new();

	public static bool IsSealed { get; private set; }

	public static int BinderCount => _binders.Count + _pending.Count;

	internal static int PendingCount => _pending.Count;

	public static void Seal()
	{
		if (IsSealed) return;

		var binders = new Dictionary<Type, TraitBinderAdapter>(_pending.Count);

		foreach (var (traitType, pending) in _pending) binders.Add(traitType, pending.Adapter);

		var globalComponents = new Dictionary<Type, GlobalComponentContribution>(_pendingGlobalComponents);
		var globalTraits = new Dictionary<Type, GlobalTraitContribution>(_pendingGlobalTraits);

		lock (_blueprintGate)
		{
			var blueprints = new Dictionary<EntityDef, EntityBlueprint>(ReferenceEqualityComparer.Instance);

			foreach (var definition in ContentStore.All<EntityDef>()
				         .OrderBy(static def => def.SafeKey, StringComparer.Ordinal)
				         .ToArray())
				blueprints.Add(definition, Build(definition, binders, globalComponents, globalTraits));

			_blueprints.Clear();
			foreach (var (definition, blueprint) in blueprints) _blueprints.Add(definition, blueprint);

			_binders.Clear();

			foreach (var (traitType, adapter) in binders) _binders.Add(traitType, adapter);

			_globalComponents.Clear();

			foreach (var (componentType, contribution) in globalComponents)
				_globalComponents.Add(componentType, contribution);

			_globalTraits.Clear();

			foreach (var (traitType, contribution) in globalTraits)
				_globalTraits.Add(traitType, contribution);

			_pending.Clear();
			_pendingGlobalComponents.Clear();
			_pendingGlobalTraits.Clear();
			IsSealed = true;
		}
	}

	public static EntityBlueprint GetBlueprint(EntityDef definition)
	{
		ArgumentNullException.ThrowIfNull(definition);
		ThrowIfNotSealed();

		lock (_blueprintGate) return GetOrBuild(definition, _binders, _globalComponents, _globalTraits);
	}

	private static EntityBlueprint GetOrBuild(
		EntityDef definition,
		IReadOnlyDictionary<Type, TraitBinderAdapter> binders,
		IReadOnlyDictionary<Type, GlobalComponentContribution> globalComponents,
		IReadOnlyDictionary<Type, GlobalTraitContribution> globalTraits)
	{
		if (_blueprints.TryGetValue(definition, out var blueprint)) return blueprint;

		blueprint = Build(definition, binders, globalComponents, globalTraits);
		_blueprints.Add(definition, blueprint);
		return blueprint;
	}

	public static Entity Create(World world, EntityDef definition)
	{
		ArgumentNullException.ThrowIfNull(world);
		return GetBlueprint(definition).Create(world);
	}

	internal static void StageBinder<TTrait>(ITraitBinder<TTrait> binder, string owner)
		where TTrait : TraitDef
	{
		ArgumentNullException.ThrowIfNull(binder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ThrowIfSealed();

		var traitType = typeof(TTrait);

		if (_pending.TryGetValue(traitType, out var existing))
			throw new InvalidOperationException(
				$"Trait binder for '{traitType.Name}' is already registered by '{existing.Owner}'.");

		_pending.Add(traitType, new PendingBinder(traitType, new TraitBinderAdapter<TTrait>(binder), owner));
	}

	internal static void StageGlobalComponent<T>(T component, string owner) where T : unmanaged
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ThrowIfSealed();

		var componentType = typeof(T);
		ThrowIfDuplicateGlobalComponent(componentType);

		_pendingGlobalComponents.Add(
			componentType,
			new GlobalComponentContribution(components => components.Add(component), owner));
	}

	internal static void StageGlobalComponent<T>(Func<EntityDef, T> factory, string owner) where T : unmanaged
	{
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ThrowIfSealed();

		var componentType = typeof(T);
		ThrowIfDuplicateGlobalComponent(componentType);

		_pendingGlobalComponents.Add(
			componentType,
			new GlobalComponentContribution(components => components.Add(factory), owner));
	}

	internal static void StageGlobalTrait(TraitDef trait, string owner)
	{
		ArgumentNullException.ThrowIfNull(trait);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ThrowIfSealed();

		var traitType = trait.GetType();

		if (_pendingGlobalTraits.TryGetValue(traitType, out var existing))
			throw new InvalidOperationException(
				$"Global trait '{traitType.Name}' is already registered by '{existing.Owner}'.");

		_pendingGlobalTraits.Add(traitType, new GlobalTraitContribution(trait, owner));
	}

	internal static bool TryUnstageBinder(Type traitType)
	{
		if (IsSealed) return false;
		return _pending.Remove(traitType);
	}

	internal static bool TryUnstageGlobalComponent(Type componentType)
	{
		if (IsSealed) return false;
		return _pendingGlobalComponents.Remove(componentType);
	}

	internal static bool TryUnstageGlobalTrait(Type traitType)
	{
		if (IsSealed) return false;
		return _pendingGlobalTraits.Remove(traitType);
	}

	internal static void Reset()
	{
		IsSealed = false;
		_pending.Clear();
		_binders.Clear();
		_pendingGlobalComponents.Clear();
		_globalComponents.Clear();
		_pendingGlobalTraits.Clear();
		_globalTraits.Clear();
		_blueprints.Clear();
		ProjectileCatalog.Reset();
	}

	private static void ThrowIfDuplicateGlobalComponent(Type componentType)
	{
		if (_pendingGlobalComponents.TryGetValue(componentType, out var existing))
			throw new InvalidOperationException(
				$"Global component '{componentType.Name}' is already registered by '{existing.Owner}'.");
	}

	private static EntityBlueprint Build(
		EntityDef definition,
		IReadOnlyDictionary<Type, TraitBinderAdapter> binders,
		IReadOnlyDictionary<Type, GlobalComponentContribution> globalComponents,
		IReadOnlyDictionary<Type, GlobalTraitContribution> globalTraits)
	{
		var components = CreateBaseComponents(definition);

		foreach (var globalComponent in globalComponents.Values) globalComponent.Contribute(components);

		var entityTraitTypes = new HashSet<Type>();

		foreach (var trait in definition.Traits)
		{
			entityTraitTypes.Add(trait.GetType());
			ContributeTrait(definition, trait, components, binders, isGlobal: false);
		}

		foreach (var (traitType, globalTrait) in globalTraits)
		{
			if (entityTraitTypes.Any(type => traitType.IsAssignableFrom(type))) continue;

			ContributeTrait(definition, globalTrait.Trait, components, binders, isGlobal: true);
		}

		var entries = components.Entries;
		var types = new ComponentType[entries.Count];
		var appliers = new Action<Entity>[entries.Count];
		var seen = new HashSet<Type>(entries.Count);

		for (var i = 0; i < entries.Count; i++)
		{
			var entry = entries[i];

			if (!seen.Add(entry.Type))
				throw new InvalidOperationException(
					$"Entity '{definition.Id}' contributes component '{entry.Type.Name}' more than once.");

			types[i] = entry.ComponentType;
			appliers[i] = entity => entry.Apply(definition, entity);
		}

		var spawnCallbacks = components.SpawnCallbacks.Count == 0
			? []
			: components.SpawnCallbacks.ToArray();

		return new EntityBlueprint(definition, new Signature(types), appliers, spawnCallbacks);
	}

	private static void ContributeTrait(
		EntityDef definition,
		TraitDef trait,
		EntityBlueprintBuilder components,
		IReadOnlyDictionary<Type, TraitBinderAdapter> binders,
		bool isGlobal)
	{
		var binder = FindBinder(binders, trait);

		if (binder is null)
			throw new InvalidOperationException(
				$"No trait binder is registered for {(isGlobal ? "global " : "")}trait '{trait.GetType().Name}' on entity '{definition.Id}'.");

		binder.Contribute(definition, trait, components);
	}

	private static EntityBlueprintBuilder CreateBaseComponents(EntityDef definition)
	{
		var components = new EntityBlueprintBuilder();

		components.Add(new HealthComponent
		{
			MaxHealth = definition.MaxHealth,
			Health = (int)(definition.MaxHealth * definition.InitHealth),
		});
		components.Add(new TransformComponent());
		components.Add(new OwnerComponent());
		components.Add(new MoveTypeComponent(definition.MoveType));
		components.Add(new CollisionComponent(definition.EnableCollision, definition.Radius));

		return components;
	}

	private static TraitBinderAdapter? FindBinder(IReadOnlyDictionary<Type, TraitBinderAdapter> binders, TraitDef trait)
	{
		for (var type = trait.GetType(); type is not null; type = type.BaseType)
			if (binders.TryGetValue(type, out var binder))
				return binder;

		return null;
	}

	private static void ThrowIfSealed()
	{
		if (IsSealed) throw new InvalidOperationException("Blueprint manager is already sealed.");
	}

	private static void ThrowIfNotSealed()
	{
		if (!IsSealed) throw new InvalidOperationException("Blueprint manager is not sealed yet.");
	}
}
