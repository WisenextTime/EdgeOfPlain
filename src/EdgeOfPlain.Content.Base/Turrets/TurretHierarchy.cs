using System;
using System.Collections.Generic;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class TurretHierarchy
{
	private readonly Dictionary<Entity, List<Entity>> _childrenByParent = [];
	private readonly Dictionary<Entity, Entity> _parentByChild = [];
	private readonly List<Entity> _orphans = [];
	private readonly List<Entity> _deadParents = [];
	private bool _initialized;

	public int ParentCount => _childrenByParent.Count;

	public int TurretCount => _parentByChild.Count;

	public static TurretHierarchy GetOrCreate(GameWorld gameWorld)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);

		var hierarchy = gameWorld.GetOrAddService(static _ => new TurretHierarchy());
		hierarchy.EnsureInitialized(gameWorld);
		return hierarchy;
	}

	public static TurretHierarchy? TryGet(GameWorld gameWorld)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);

		if (!gameWorld.TryGetService<TurretHierarchy>(out var hierarchy)) return null;
		hierarchy.EnsureInitialized(gameWorld);
		return hierarchy;
	}

	public void Attach(GameWorld gameWorld, Entity parent, Entity turret)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		EnsureInitialized(gameWorld);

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

	public bool TryGetParent(GameWorld gameWorld, Entity turret, out Entity parent)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		EnsureInitialized(gameWorld);
		var world = gameWorld.World;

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
		    gameWorld.Units.TryResolve(world, mount.Parent, out parent))
		{
			Attach(gameWorld, parent, turret);
			return true;
		}

		parent = default;
		return false;
	}

	public IReadOnlyList<Entity> GetChildren(GameWorld gameWorld, Entity parent)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		EnsureInitialized(gameWorld);

		return _childrenByParent.TryGetValue(parent, out var children) ? children : [];
	}

	public int DestroyChildren(GameWorld gameWorld, Entity parent)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		EnsureInitialized(gameWorld);
		var world = gameWorld.World;

		if (!_childrenByParent.Remove(parent, out var children)) return 0;

		var destroyed = 0;

		for (var i = 0; i < children.Count; i++)
		{
			var child = children[i];
			_parentByChild.Remove(child);

			if (!world.IsAlive(child)) continue;

			gameWorld.Units.Unregister(child);
			world.Destroy(child);
			destroyed++;
		}

		return destroyed;
	}

	public void Rebuild(GameWorld gameWorld)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		var world = gameWorld.World;

		_childrenByParent.Clear();
		_parentByChild.Clear();
		_orphans.Clear();
		_deadParents.Clear();
		_initialized = true;

		var query = new QueryDescription().WithAll<TurretMountComponent>();

		world.Query(in query, (Entity turretEntity, ref TurretMountComponent mount) =>
		{
			if (gameWorld.Units.TryResolve(world, mount.Parent, out var parentEntity))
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

	internal List<Entity>? GetChildrenMutable(GameWorld gameWorld, Entity parent)
	{
		EnsureInitialized(gameWorld);
		return _childrenByParent.GetValueOrDefault(parent);
	}

	internal void RemoveDeadChildAt(Entity parent, List<Entity> children, int index)
	{
		var child = children[index];
		_parentByChild.Remove(child);
		children.RemoveAt(index);

		if (children.Count == 0) _childrenByParent.Remove(parent);
	}

	internal int PruneOrphansAndDeadParents(GameWorld gameWorld, int aliveHostsWithTurrets)
	{
		EnsureInitialized(gameWorld);
		var world = gameWorld.World;
		var destroyed = 0;

		if (_orphans.Count > 0)
		{
			for (var i = 0; i < _orphans.Count; i++)
			{
				var orphan = _orphans[i];
				if (!world.IsAlive(orphan)) continue;

				gameWorld.Units.Unregister(orphan);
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
			destroyed += DestroyChildren(gameWorld, _deadParents[i]);

		_deadParents.Clear();
		return destroyed;
	}

	private void EnsureInitialized(GameWorld gameWorld)
	{
		if (!_initialized) Rebuild(gameWorld);
	}

	private void RemoveChildFromParent(Entity parent, Entity child)
	{
		if (!_childrenByParent.TryGetValue(parent, out var children)) return;

		children.Remove(child);
		if (children.Count == 0) _childrenByParent.Remove(parent);
	}
}
