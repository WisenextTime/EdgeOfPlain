using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Arch.Core;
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

	private static readonly Dictionary<Type, PendingBinder> _pending = [];
	private static readonly Dictionary<Type, TraitBinderAdapter> _binders = [];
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

		lock (_blueprintGate)
		{
			foreach (var definition in ContentStore.All<EntityDef>().ToArray()) GetOrBuild(definition, binders);

			_binders.Clear();

			foreach (var (traitType, adapter) in binders) _binders.Add(traitType, adapter);

			_pending.Clear();
			IsSealed = true;
		}
	}

	public static EntityBlueprint GetBlueprint(EntityDef definition)
	{
		ArgumentNullException.ThrowIfNull(definition);
		ThrowIfNotSealed();

		lock (_blueprintGate) return GetOrBuild(definition, _binders);
	}

	private static EntityBlueprint GetOrBuild(EntityDef definition, IReadOnlyDictionary<Type, TraitBinderAdapter> binders)
	{
		if (_blueprints.TryGetValue(definition, out var blueprint)) return blueprint;

		blueprint = Build(definition, binders);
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

	internal static bool TryUnstageBinder(Type traitType)
	{
		if (IsSealed) return false;
		return _pending.Remove(traitType);
	}

	internal static void Reset()
	{
		IsSealed = false;
		_pending.Clear();
		_binders.Clear();
		_blueprints.Clear();
	}

	private static EntityBlueprint Build(EntityDef definition, IReadOnlyDictionary<Type, TraitBinderAdapter> binders)
	{
		var components = CreateBaseComponents(definition);

		foreach (var trait in definition.Traits)
		{
			if (trait is null)
				throw new InvalidOperationException($"Entity '{definition.Id}' contains a null trait.");

			var binder = FindBinder(binders, trait);

			if (binder is null)
				throw new InvalidOperationException(
					$"No trait binder is registered for trait '{trait.GetType().Name}' on entity '{definition.Id}'.");

			binder.Contribute(definition, trait, components);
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

		return new EntityBlueprint(definition, new Signature(types), appliers);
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
