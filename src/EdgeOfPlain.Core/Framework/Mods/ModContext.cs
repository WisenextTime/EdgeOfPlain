using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.Core.Game.Worlds.Triggers;
using Zio;

namespace EdgeOfPlain.Core.Framework.Mods;

public class ModContext : IDisposable
{
	private readonly List<Type> _registeredTraitBinders = [];
	private readonly List<Type> _registeredGlobalComponents = [];
	private readonly List<Type> _registeredGlobalTraits = [];
	private readonly List<ContentDef> _registeredDefs = [];
	private readonly List<Type> _registeredAppliers = [];
	private readonly List<Type> _registeredCoreAppliers = [];
	private readonly List<IQueueSystem> _registeredQueues = [];
	private readonly List<IFrameSystem> _registeredFrameSystems = [];
	private readonly List<Type> _registeredMapSchemaTypes = [];
	private readonly List<Type> _registeredTriggerConditions = [];
	private readonly List<Type> _registeredTriggerActions = [];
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

	public void AddTraitBinder<TTrait>(ITraitBinder<TTrait> binder) where TTrait : TraitDef
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(binder);

		BlueprintManager.StageBinder(binder, SourceMod.ModInfo.Id);
		_registeredTraitBinders.Add(typeof(TTrait));
	}

	public void AddMapSchemaType<T>()
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);

		MapSchemaRegistry.RegisterType(typeof(T));
		_registeredMapSchemaTypes.Add(typeof(T));
	}

	public void AddTriggerCondition<TDef>(ITriggerConditionCompiler<TDef> compiler)
		where TDef : TriggerConditionDef
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(compiler);

		TriggerConditionRegistry.Register(compiler);
		_registeredTriggerConditions.Add(typeof(TDef));
	}

	public void AddTriggerAction<TDef>(ITriggerActionCompiler<TDef> compiler)
		where TDef : TriggerActionDef
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(compiler);

		TriggerActionRegistry.Register(compiler);
		_registeredTriggerActions.Add(typeof(TDef));
	}

	public void AddGlobalComponent<T>(T component) where T : unmanaged
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);

		BlueprintManager.StageGlobalComponent(component, SourceMod.ModInfo.Id);
		_registeredGlobalComponents.Add(typeof(T));
	}

	public void AddGlobalComponent<T>(Func<EntityDef, T> factory) where T : unmanaged
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(factory);

		BlueprintManager.StageGlobalComponent(factory, SourceMod.ModInfo.Id);
		_registeredGlobalComponents.Add(typeof(T));
	}

	public void AddGlobalTrait<TTrait>(TTrait trait) where TTrait : TraitDef
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(trait);

		BlueprintManager.StageGlobalTrait(trait, SourceMod.ModInfo.Id);
		_registeredGlobalTraits.Add(trait.GetType());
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
		foreach (var conditionType in _registeredTriggerConditions)
			TriggerConditionRegistry.TryUnregister(conditionType);

		foreach (var actionType in _registeredTriggerActions)
			TriggerActionRegistry.TryUnregister(actionType);

		foreach (var schemaType in _registeredMapSchemaTypes)
			MapSchemaRegistry.TryUnregister(schemaType);

		foreach (var traitType in _registeredTraitBinders)
			BlueprintManager.TryUnstageBinder(traitType);

		foreach (var componentType in _registeredGlobalComponents)
			BlueprintManager.TryUnstageGlobalComponent(componentType);

		foreach (var traitType in _registeredGlobalTraits)
			BlueprintManager.TryUnstageGlobalTrait(traitType);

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
		_registeredTraitBinders.Clear();
		_registeredGlobalComponents.Clear();
		_registeredGlobalTraits.Clear();
		_registeredDefs.Clear();
		_registeredAppliers.Clear();
		_registeredCoreAppliers.Clear();
		_registeredQueues.Clear();
		_registeredFrameSystems.Clear();
		_registeredMapSchemaTypes.Clear();
		_registeredTriggerConditions.Clear();
		_registeredTriggerActions.Clear();
	}

	public void Dispose()
	{
		Clear();
		IsDisposed = true;
		GC.SuppressFinalize(this);
	}
}
