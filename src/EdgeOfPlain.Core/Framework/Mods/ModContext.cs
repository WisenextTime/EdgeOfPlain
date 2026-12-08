using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using Zio;

namespace EdgeOfPlain.Core.Framework.Mods;

public class ModContext : IDisposable
{
	private readonly List<Type> _registeredComponents = [];
	private readonly List<ContentDef> _registeredDefs = [];
	private readonly List<Type> _registeredAppliers = [];
	private readonly List<Type> _registeredCoreAppliers = [];
	private readonly List<IQueueSystem> _registeredQueues = [];
	private readonly List<IFrameSystem> _registeredFrameSystems = [];
	public bool IsDisposed { get; private set; }

	public ModContext(Mod sourceMod)
	{
		ArgumentNullException.ThrowIfNull(sourceMod);
		SourceMod = sourceMod;
	}

	private Mod SourceMod { get; }

	public void AddContent(ContentDef content)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(content);
		content.SourceMod = SourceMod.ModInfo;
		ContentStore.Add(content);
		_registeredDefs.Add(content);
	}

	public void AddComponent<T>(Func<EntityDef, T> factory) where T : unmanaged
		=> AddComponent(factory, ComponentScope<EntityDef>.All);

	public void AddComponent<TDef, T>(Func<TDef, T> factory, ComponentScope<TDef> scope)
		where TDef : EntityDef where T : unmanaged
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentNullException.ThrowIfNull(scope);

		ComponentManager.StageComponent(factory, scope, SourceMod.ModInfo.Id);
		_registeredComponents.Add(typeof(T));
	}

	public void AddApplier<TCommand>(ICommandApplier<TCommand> applier) where TCommand : struct, ICommand
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(applier);

		CommandRegistry.RegisterApplier(applier);
		_registeredAppliers.Add(typeof(TCommand));
	}

	public void AddCoreApplier<TCommand>(ICoreCommandApplier<TCommand> applier) where TCommand : struct, ICommand
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(applier);

		CommandRegistry.RegisterCoreApplier(applier);
		_registeredCoreAppliers.Add(typeof(TCommand));
	}

	public void AddFrameSystem(IFrameSystem system)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(system);

		CommandRegistry.RegisterFrameSystem(system);
		_registeredFrameSystems.Add(system);
	}

	public void AddQueue(IQueueSystem queue)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(queue);

		CommandRegistry.RegisterQueue(queue);
		_registeredQueues.Add(queue);
	}

	public void AddIcon(string iconPath)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		var solvedPath = new UPath($"{FileIO.Assets.FullName}/{SourceMod.ModInfo.Id}/{iconPath}");
		IconManager.Register(solvedPath);
	}

	internal void Return()
	{
		foreach (var component in _registeredComponents)
			ComponentManager.TryUnstageComponent(component);

		foreach (var def in _registeredDefs)
			ContentStore.TryRemove(def);

		foreach (var applier in _registeredAppliers)
			CommandRegistry.TryUnregisterApplier(applier);

		foreach (var applier in _registeredCoreAppliers)
			CommandRegistry.TryUnregisterCoreApplier(applier);

		foreach (var queue in _registeredQueues)
			CommandRegistry.TryUnregisterQueue(queue);

		foreach (var system in _registeredFrameSystems)
			CommandRegistry.TryUnregisterFrameSystem(system);
	}

	private void Clear()
	{
		_registeredComponents.Clear();
		_registeredDefs.Clear();
		_registeredAppliers.Clear();
		_registeredCoreAppliers.Clear();
		_registeredQueues.Clear();
		_registeredFrameSystems.Clear();
	}

	public void Dispose()
	{
		Clear();
		IsDisposed = true;
		GC.SuppressFinalize(this);
	}
}