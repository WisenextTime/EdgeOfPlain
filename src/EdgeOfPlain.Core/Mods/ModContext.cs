using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Triggers;
using EdgeOfPlain.Core.Game.Worlds;
using Zio;

namespace EdgeOfPlain.Core.Mods;

public class ModContext : IDisposable
{
	private readonly List<Type> _registeredTraitBinders = [];
	private readonly List<Type> _registeredGlobalComponents = [];
	private readonly List<Type> _registeredGlobalTraits = [];
	private readonly List<ContentDef> _registeredDefs = [];
	private readonly List<Type> _registeredAppliers = [];
	private readonly List<Type> _registeredCoreAppliers = [];
	private readonly List<IQueueSystem> _registeredQueues = [];
	private readonly List<object> _registeredFrameSystems = [];
	private readonly List<IEntityLifecycleListener> _registeredLifecycleListeners = [];
	private readonly List<IWorldSnapshotParticipant> _registeredSnapshotParticipants = [];
	private readonly List<Type> _registeredMapSchemaTypes = [];
	private readonly List<Type> _registeredTriggerEvents = [];
	private readonly List<Type> _registeredTriggerConditions = [];
	private readonly List<Type> _registeredTriggerActions = [];
	public bool IsDisposed { get; private set; }

	public ModContext(Mod sourceMod, GameContent content, AssetReader? assets = null)
	{
		ArgumentNullException.ThrowIfNull(sourceMod);
		ArgumentNullException.ThrowIfNull(content);
		SourceMod = sourceMod;
		Content = content;
		Assets = assets;
	}

	public Mod SourceMod { get; }

	public GameContent Content { get; }

	public AssetReader? Assets { get; }

	public void AddContent(ContentDef content)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(content);
		content.SourceMod = SourceMod.ModInfo;
		Content.Store.Add(content);
		_registeredDefs.Add(content);
	}

	public void AddTraitBinder<TTrait>(ITraitBinder<TTrait> binder) where TTrait : TraitDef
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(binder);

		Content.Blueprints.StageBinder(binder, SourceMod.ModInfo.Id);
		_registeredTraitBinders.Add(typeof(TTrait));
	}

	public void AddMapSchemaType<T>()
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);

		Content.Schema.RegisterType(typeof(T));
		_registeredMapSchemaTypes.Add(typeof(T));
	}

	public void AddTriggerEvent<TDef>(ITriggerEventCompiler<TDef> compiler)
		where TDef : TriggerEventDef
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(compiler);

		Content.Triggers.RegisterEvent(compiler);
		_registeredTriggerEvents.Add(typeof(TDef));
	}

	public void AddTriggerCondition<TDef>(ITriggerConditionCompiler<TDef> compiler)
		where TDef : TriggerConditionDef
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(compiler);

		Content.Triggers.RegisterCondition(compiler);
		_registeredTriggerConditions.Add(typeof(TDef));
	}

	public void AddTriggerAction<TDef>(ITriggerActionCompiler<TDef> compiler)
		where TDef : TriggerActionDef
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(compiler);

		Content.Triggers.RegisterAction(compiler);
		_registeredTriggerActions.Add(typeof(TDef));
	}

	public void AddGlobalComponent<T>(T component) where T : unmanaged
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);

		Content.Blueprints.StageGlobalComponent(component, SourceMod.ModInfo.Id);
		_registeredGlobalComponents.Add(typeof(T));
	}

	public void AddGlobalComponent<T>(Func<EntityDef, T> factory) where T : unmanaged
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(factory);

		Content.Blueprints.StageGlobalComponent(factory, SourceMod.ModInfo.Id);
		_registeredGlobalComponents.Add(typeof(T));
	}

	public Arch.Core.ComponentType RegisterComponent<T>() where T : unmanaged
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		return Content.Components.Register<T>();
	}

	public void AddGlobalTrait<TTrait>(TTrait trait) where TTrait : TraitDef
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(trait);

		Content.Blueprints.StageGlobalTrait(trait, SourceMod.ModInfo.Id);
		_registeredGlobalTraits.Add(trait.GetType());
	}

	public void AddApplier<TCommand>(ICommandApplier<TCommand> applier) where TCommand : struct, ICommand
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(applier);

		Content.Commands.RegisterApplier(applier);
		_registeredAppliers.Add(typeof(TCommand));
	}

	public void AddCoreApplier<TCommand>(ICoreCommandApplier<TCommand> applier) where TCommand : struct, ICommand
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(applier);

		Content.Commands.RegisterCoreApplier(applier);
		_registeredCoreAppliers.Add(typeof(TCommand));
	}

	public void AddFrameSystem(IFrameSystem system)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(system);

		Content.Systems.RegisterFrameSystem(system);
		_registeredFrameSystems.Add(system);
	}

	public void AddFrameSystem(Func<GameWorld, IFrameSystem> factory)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(factory);

		var key = Content.Systems.RegisterFrameSystem(factory);
		_registeredFrameSystems.Add(key);
	}

	public void AddEntityLifecycle(IEntityLifecycleListener listener)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(listener);

		Content.Systems.RegisterLifecycleListener(listener);
		_registeredLifecycleListeners.Add(listener);
	}

	public void AddSnapshotParticipant(IWorldSnapshotParticipant participant)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(participant);

		Content.Systems.RegisterSnapshotParticipant(participant);
		_registeredSnapshotParticipants.Add(participant);
	}

	public void AddQueue(IQueueSystem queue)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		ArgumentNullException.ThrowIfNull(queue);

		Content.Systems.RegisterQueue(queue);
		_registeredQueues.Add(queue);
	}

	public void AddIcon(string iconPath)
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
		var assets = Assets ?? throw new InvalidOperationException(
			"ModContext has no AssetReader attached and cannot register icons.");
		var solvedPath = new UPath($"{FileMountTable.AssetsRoot}/{SourceMod.ModInfo.Id}/{iconPath}");
		Content.Icons.Register(solvedPath, assets);
	}

	internal void Return()
	{
		foreach (var eventType in _registeredTriggerEvents)
			Content.Triggers.TryUnregisterEvent(eventType);

		foreach (var conditionType in _registeredTriggerConditions)
			Content.Triggers.TryUnregisterCondition(conditionType);

		foreach (var actionType in _registeredTriggerActions)
			Content.Triggers.TryUnregisterAction(actionType);

		foreach (var schemaType in _registeredMapSchemaTypes)
			Content.Schema.TryUnregisterType(schemaType);

		foreach (var traitType in _registeredTraitBinders)
			Content.Blueprints.TryUnstageBinder(traitType);

		foreach (var componentType in _registeredGlobalComponents)
			Content.Blueprints.TryUnstageGlobalComponent(componentType);

		foreach (var traitType in _registeredGlobalTraits)
			Content.Blueprints.TryUnstageGlobalTrait(traitType);

		foreach (var def in _registeredDefs)
			Content.Store.TryRemove(def);

		foreach (var applier in _registeredAppliers)
			Content.Commands.TryUnregisterApplier(applier);

		foreach (var applier in _registeredCoreAppliers)
			Content.Commands.TryUnregisterCoreApplier(applier);

		foreach (var queue in _registeredQueues)
			Content.Systems.TryUnregisterQueue(queue);

		foreach (var system in _registeredFrameSystems)
			Content.Systems.TryUnregisterFrameSystem(system);

		foreach (var listener in _registeredLifecycleListeners)
			Content.Systems.TryUnregisterLifecycleListener(listener);

		foreach (var participant in _registeredSnapshotParticipants)
			Content.Systems.TryUnregisterSnapshotParticipant(participant);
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
		_registeredLifecycleListeners.Clear();
		_registeredSnapshotParticipants.Clear();
		_registeredMapSchemaTypes.Clear();
		_registeredTriggerEvents.Clear();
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
