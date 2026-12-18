using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Content.Components.Turrets;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Content.Behaviors.Turrets;

public sealed class TurretHierarchy
{
	private static readonly ConditionalWeakTable<World, TurretHierarchy> _byWorld = new();

	private readonly Dictionary<Entity, List<Entity>> _childrenByParent = [];
	private readonly Dictionary<Entity, Entity> _parentByChild = [];
	private readonly List<Entity> _orphans = [];
	private readonly List<Entity> _deadParents = [];
	private bool _initialized;

	private TurretHierarchy() { }

	public int ParentCount => _childrenByParent.Count;

	public int TurretCount => _parentByChild.Count;

	public static TurretHierarchy GetOrCreate(World world)
	{
		ArgumentNullException.ThrowIfNull(world);

		var hierarchy = _byWorld.GetValue(world, static _ => new TurretHierarchy());
		hierarchy.EnsureInitialized(world);
		return hierarchy;
	}

	public static TurretHierarchy? TryGet(World world)
	{
		ArgumentNullException.ThrowIfNull(world);

		if (!_byWorld.TryGetValue(world, out var hierarchy)) return null;
		hierarchy.EnsureInitialized(world);
		return hierarchy;
	}

	public static void Dispose(World world)
	{
		ArgumentNullException.ThrowIfNull(world);
		_byWorld.Remove(world);
	}

	public void Attach(World world, Entity parent, Entity turret)
	{
		ArgumentNullException.ThrowIfNull(world);
		EnsureInitialized(world);

		if (_parentByChild.TryGetValue(turret, out var previousParent))
		{
			if (previousParent == parent) return;
			RemoveChildFromParent(previousParent, turret);
		}

		if (!_childrenByParent.TryGetValue(parent, out var children))
		{
			children = [];
			_childrenByParent.Add(parent, children);
		}

		children.Add(turret);
		_parentByChild[turret] = parent;
	}

	public bool Detach(Entity turret)
	{
		if (!_parentByChild.Remove(turret, out var parent)) return false;

		RemoveChildFromParent(parent, turret);
		return true;
	}

	public bool TryGetParent(World world, Entity turret, out Entity parent)
	{
		ArgumentNullException.ThrowIfNull(world);
		EnsureInitialized(world);

		if (_parentByChild.TryGetValue(turret, out parent))
		{
			if (world.IsAlive(parent)) return true;

			_parentByChild.Remove(turret);
			RemoveChildFromParent(parent, turret);
			parent = default;
			return false;
		}

		if (world.IsAlive(turret) &&
		    turret.TryGet<TurretMountComponent>(out var mount) &&
		    UnitRegistry.TryGet(world)?.TryResolve(world, mount.Parent, out parent) == true)
		{
			Attach(world, parent, turret);
			return true;
		}

		parent = default;
		return false;
	}

	public IReadOnlyList<Entity> GetChildren(World world, Entity parent)
	{
		ArgumentNullException.ThrowIfNull(world);
		EnsureInitialized(world);

		return _childrenByParent.TryGetValue(parent, out var children) ? children : [];
	}

	public int DestroyChildren(World world, Entity parent)
	{
		ArgumentNullException.ThrowIfNull(world);
		EnsureInitialized(world);

		if (!_childrenByParent.Remove(parent, out var children)) return 0;

		var units = UnitRegistry.TryGet(world);
		var destroyed = 0;

		for (var i = 0; i < children.Count; i++)
		{
			var child = children[i];
			_parentByChild.Remove(child);

			if (!world.IsAlive(child)) continue;

			units?.Unregister(child);
			world.Destroy(child);
			destroyed++;
		}

		return destroyed;
	}

	public void Rebuild(World world)
	{
		ArgumentNullException.ThrowIfNull(world);

		_childrenByParent.Clear();
		_parentByChild.Clear();
		_orphans.Clear();
		_deadParents.Clear();
		_initialized = true;

		var units = UnitRegistry.TryGet(world);
		var query = new QueryDescription().WithAll<TurretMountComponent>();

		world.Query(in query, (Entity turretEntity, ref TurretMountComponent mount) =>
		{
			if (units is not null && units.TryResolve(world, mount.Parent, out var parentEntity))
			{
				if (!_childrenByParent.TryGetValue(parentEntity, out var children))
				{
					children = [];
					_childrenByParent.Add(parentEntity, children);
				}

				children.Add(turretEntity);
				_parentByChild[turretEntity] = parentEntity;
			}
			else
			{
				_orphans.Add(turretEntity);
			}
		});
	}

	internal List<Entity>? GetChildrenMutable(World world, Entity parent)
	{
		EnsureInitialized(world);
		return _childrenByParent.GetValueOrDefault(parent);
	}

	internal void RemoveDeadChildAt(Entity parent, List<Entity> children, int index)
	{
		var child = children[index];
		_parentByChild.Remove(child);
		children.RemoveAt(index);

		if (children.Count == 0) _childrenByParent.Remove(parent);
	}

	internal int PruneOrphansAndDeadParents(World world, int aliveHostsWithTurrets)
	{
		EnsureInitialized(world);
		var destroyed = 0;

		if (_orphans.Count > 0)
		{
			var units = UnitRegistry.TryGet(world);

			for (var i = 0; i < _orphans.Count; i++)
			{
				var orphan = _orphans[i];
				if (!world.IsAlive(orphan)) continue;

				units?.Unregister(orphan);
				world.Destroy(orphan);
				destroyed++;
			}

			_orphans.Clear();
		}

		if (_childrenByParent.Count <= aliveHostsWithTurrets) return destroyed;

		_deadParents.Clear();
		foreach (var parent in _childrenByParent.Keys)
			if (!world.IsAlive(parent))
				_deadParents.Add(parent);

		for (var i = 0; i < _deadParents.Count; i++)
			destroyed += DestroyChildren(world, _deadParents[i]);

		_deadParents.Clear();
		return destroyed;
	}

	private void EnsureInitialized(World world)
	{
		if (!_initialized) Rebuild(world);
	}

	private void RemoveChildFromParent(Entity parent, Entity child)
	{
		if (!_childrenByParent.TryGetValue(parent, out var children)) return;

		children.Remove(child);
		if (children.Count == 0) _childrenByParent.Remove(parent);
	}
}
