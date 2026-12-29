using System;
using System.Collections.Generic;
using EdgeOfPlain.Client.Api.Input;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.Api.UI.Hud;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Mods.Loading;

namespace EdgeOfPlain.Client.Api.Mods;

public sealed class ClientModContext : IDisposable
{
	private readonly List<Action> _rollbacks = [];
	private bool _rolledBack;

	public ClientModContext(ClientMod sourceMod, IClientHost client, EngineSession session)
	{
		SourceMod = sourceMod ?? throw new ArgumentNullException(nameof(sourceMod));
		Client = client ?? throw new ArgumentNullException(nameof(client));
		Session = session ?? throw new ArgumentNullException(nameof(session));
	}

	public bool IsDisposed { get; private set; }

	public ClientMod SourceMod { get; }

	public IClientHost Client { get; }

	public EngineSession Session { get; }

	public GameContent Content => Session.Content;

	public AssetReader Assets => Session.Assets;

	public UiThemeRegistry Themes => Client.Themes;

	public UiXmlLoader UiXml => Client.UiXml;

	public GameHudRegistry Huds => Client.Huds;

	public ActionCommandRegistry Actions => Client.Actions;

	public EventBus Events => Client.Events;

	public void RegisterWidget(string tag, Func<UiTheme?, UiElement> factory)
	{
		ArgumentNullException.ThrowIfNull(factory);
		RegisterWidget(tag, (theme, _) => factory(theme));
	}

	public void RegisterWidget(string tag, Func<UiTheme?, UiXmlContext, UiElement> factory)
	{
		ThrowIfDisposed();
		_rollbacks.Add(UiXml.RegisterWidgetWithRollback(tag, factory));
	}

	public void RegisterAttributeBinder<TElement>(
		Func<TElement, string, string, UiXmlContext, bool> attributeSetter,
		Func<TElement, string, UiXmlContext, bool>? innerTextSetter = null)
		where TElement : UiElement
	{
		ThrowIfDisposed();
		_rollbacks.Add(UiXml.RegisterAttributeBinderWithRollback(attributeSetter, innerTextSetter));
	}

	public void RegisterValueConverter<T>(Func<string, UiXmlContext, T> converter)
	{
		ThrowIfDisposed();
		_rollbacks.Add(UiXml.RegisterValueConverterWithRollback(converter));
	}

	public void RegisterTheme(string name, UiTheme theme)
	{
		ThrowIfDisposed();
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(theme);

		var key = Qualify(name, allowDefault: false);
		var hadPrevious = Themes.Themes.TryGetValue(key, out var previous);
		Themes.Add(key, theme);

		_rollbacks.Add(() =>
		{
			if (!Themes.Themes.TryGetValue(key, out var current) || !ReferenceEquals(current, theme))
				return;

			if (hadPrevious && previous is not null) Themes.Add(key, previous);
			else Themes.Remove(key, theme);
		});
	}

	public void RegisterHud(string key, Func<GameHudContext, IGameHud> factory)
	{
		ThrowIfDisposed();
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(factory);

		var resolvedKey = Qualify(key, allowDefault: true);
		var hadPrevious = Huds.Huds.TryGetValue(resolvedKey, out var previous);
		Huds.RegisterHud(resolvedKey, factory);

		_rollbacks.Add(() =>
		{
			if (!Huds.Huds.TryGetValue(resolvedKey, out var current) || !ReferenceEquals(current, factory))
				return;

			if (hadPrevious && previous is not null) Huds.RegisterHud(resolvedKey, previous);
			else Huds.UnregisterHud(resolvedKey, factory);
		});
	}

	public void RegisterHudOverlay(string id, Func<GameHudContext, IGameHudOverlay> factory, int order = 0)
	{
		ThrowIfDisposed();
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentNullException.ThrowIfNull(factory);

		var resolvedId = Qualify(id, allowDefault: false);
		Huds.RegisterOverlay(resolvedId, factory, order);

		_rollbacks.Add(() => Huds.UnregisterOverlay(resolvedId, factory));
	}

	public void SetActiveHudKeyResolver(Func<IMatchSessionView, string?> resolver)
	{
		ThrowIfDisposed();
		ArgumentNullException.ThrowIfNull(resolver);

		var previous = Huds.ActiveHudKeyResolver;
		Huds.ActiveHudKeyResolver = resolver;

		_rollbacks.Add(() =>
		{
			if (ReferenceEquals(Huds.ActiveHudKeyResolver, resolver))
				Huds.ActiveHudKeyResolver = previous;
		});
	}

	public void RegisterActionCommand<TCommand>(
		string actionId,
		TryCreateActionCommand<TCommand> factory,
		InputTrigger trigger = InputTrigger.Pressed,
		InputChord? defaultBinding = null)
		where TCommand : struct, INetworkCommand
	{
		ArgumentNullException.ThrowIfNull(factory);
		RegisterActionHandler(actionId, ActionCommandRegistry.WrapTryCommand(factory), trigger, defaultBinding);
	}

	public void RegisterActionCommand<TCommand>(
		string actionId,
		TryCreateActionCommand<TCommand> factory,
		Key defaultKey,
		KeyModifiers defaultModifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		where TCommand : struct, INetworkCommand
		=> RegisterActionCommand(actionId, factory, trigger, InputChord.FromKey(defaultKey, defaultModifiers));

	public void RegisterActionCommand<TCommand>(
		string actionId,
		Func<GameActionContext, TCommand> factory,
		InputTrigger trigger = InputTrigger.Pressed,
		InputChord? defaultBinding = null)
		where TCommand : struct, INetworkCommand
	{
		ArgumentNullException.ThrowIfNull(factory);
		RegisterActionHandler(actionId, ActionCommandRegistry.WrapCommand(factory), trigger, defaultBinding);
	}

	public void RegisterActionCommand<TCommand>(
		string actionId,
		Func<GameActionContext, TCommand> factory,
		Key defaultKey,
		KeyModifiers defaultModifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		where TCommand : struct, INetworkCommand
		=> RegisterActionCommand(actionId, factory, trigger, InputChord.FromKey(defaultKey, defaultModifiers));

	public void RegisterActionCommand<TCommand>(
		string actionId,
		Func<GameActionContext, TCommand?> factory,
		InputTrigger trigger = InputTrigger.Pressed,
		InputChord? defaultBinding = null)
		where TCommand : struct, INetworkCommand
	{
		ArgumentNullException.ThrowIfNull(factory);
		RegisterActionHandler(actionId, ActionCommandRegistry.WrapNullableCommand(factory), trigger, defaultBinding);
	}

	public void RegisterActionCommand<TCommand>(
		string actionId,
		Func<GameActionContext, TCommand?> factory,
		Key defaultKey,
		KeyModifiers defaultModifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		where TCommand : struct, INetworkCommand
		=> RegisterActionCommand(actionId, factory, trigger, InputChord.FromKey(defaultKey, defaultModifiers));

	public void RegisterActionHandler(
		string actionId,
		Func<GameActionContext, bool> handler,
		InputTrigger trigger = InputTrigger.Pressed,
		InputChord? defaultBinding = null)
	{
		ThrowIfDisposed();
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		ArgumentNullException.ThrowIfNull(handler);

		var resolvedId = Qualify(actionId, allowDefault: false);
		_rollbacks.Add(Actions.BindHandlerWithRollback(resolvedId, handler, trigger, defaultBinding));
	}

	public void RegisterActionHandler(
		string actionId,
		Func<GameActionContext, bool> handler,
		Key defaultKey,
		KeyModifiers defaultModifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		=> RegisterActionHandler(actionId, handler, trigger, InputChord.FromKey(defaultKey, defaultModifiers));

	internal void Rollback()
	{
		if (_rolledBack) return;
		_rolledBack = true;

		for (var i = _rollbacks.Count - 1; i >= 0; i--)
			_rollbacks[i]();
		_rollbacks.Clear();
	}

	public void Dispose()
	{
		if (IsDisposed) return;
		IsDisposed = true;
		_rollbacks.Clear();
	}

	private string Qualify(string key, bool allowDefault)
	{
		if (key.Contains(':') || allowDefault && key.Equals(GameHudRegistry.DefaultKey, StringComparison.OrdinalIgnoreCase))
			return key;

		return $"{SourceMod.ModInfo.Id}:{key}";
	}

	private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(IsDisposed, this);
}
