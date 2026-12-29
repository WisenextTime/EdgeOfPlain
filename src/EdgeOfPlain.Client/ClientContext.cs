using System;
using EdgeOfPlain.Client.Api.Input;
using EdgeOfPlain.Client.Input;
using EdgeOfPlain.Client.Api.Mods;
using EdgeOfPlain.Client.Mods;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Shaders;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Hud;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Mods.Loading;
using SFML.Graphics;

namespace EdgeOfPlain.Client;

public sealed class ClientContext : IClientHost, IDisposable
{
	private readonly IDisposable _defaultBindingsSubscription;
	private IDisposable? _logScope;
	private bool _disposed;

	public ClientContext(
		IGameWindow window,
		UiFonts fonts,
		IRenderTarget renderTarget,
		IUiSurface ui,
		IRenderTarget? screenTarget = null,
		EventBus? events = null,
		ClientAssetCatalog? assets = null,
		UiThemeRegistry? themes = null,
		ShaderLoader? shaders = null,
		GameHudRegistry? huds = null,
		ActionCommandRegistry? actions = null,
		KeyBindingRegistry? keyBindings = null)
	{
		Window = window ?? throw new ArgumentNullException(nameof(window));
		Fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
		RenderTarget = renderTarget ?? throw new ArgumentNullException(nameof(renderTarget));
		ScreenTarget = screenTarget ?? renderTarget;
		Ui = ui ?? throw new ArgumentNullException(nameof(ui));
		WorldCamera = new Camera2DState(window.Camera);
		Events = events ?? new EventBus();
		Assets = assets ?? new ClientAssetCatalog();
		Themes = themes ?? new UiThemeRegistry();
		Shaders = shaders ?? new ShaderLoader();
		Huds = huds ?? new GameHudRegistry();
		Actions = actions ?? new ActionCommandRegistry();
		KeyBindings = keyBindings ?? new KeyBindingRegistry();
		_defaultBindingsSubscription = KeyBindings.AttachDefaultsSource(Actions);
		UiXml = new UiXmlLoader(
			Themes,
			() => Session?.Assets,
			() => Session?.Content.Localization ?? LocalizationStore.DefaultFallback,
			() => Session?.Content.Icons);
	}

	public IGameWindow Window { get; }

	public UiFonts Fonts { get; }

	public IRenderTarget RenderTarget { get; }

	public IRenderTarget ScreenTarget { get; }

	public IUiSurface Ui { get; }

	public Camera2DState WorldCamera { get; }

	public EventBus Events { get; }

	public ClientAssetCatalog Assets { get; }

	public UiThemeRegistry Themes { get; }

	public ShaderLoader Shaders { get; }

	public GameHudRegistry Huds { get; }

	public ActionCommandRegistry Actions { get; }

	public KeyBindingRegistry KeyBindings { get; }

	public UiXmlLoader UiXml { get; }

	public EngineSession? Session { get; private set; }

	public ClientModSession? ClientMods { get; private set; }

	public EngineSession RequiredSession => Session
		?? throw new InvalidOperationException("Engine session has not been attached to ClientContext yet.");

	internal void AttachLogScope(IDisposable logScope)
	{
		ArgumentNullException.ThrowIfNull(logScope);
		if (!ReferenceEquals(_logScope, logScope))
			_logScope?.Dispose();
		_logScope = logScope;
	}

	public void AttachSession(EngineSession session, ClientModSession? clientMods = null)
	{
		ArgumentNullException.ThrowIfNull(session);
		if (ClientMods is not null && !ReferenceEquals(ClientMods, clientMods))
			ClientMods.Dispose();
		if (Session is not null && !ReferenceEquals(Session, session))
			Session.Dispose();
		Session = session;
		ClientMods = clientMods;
		Assets.AttachReader(session.Assets);
	}

	public void Exit() => Window.Close();

	public void Dispose()
	{
		if (_disposed) return;
		_disposed = true;
		_defaultBindingsSubscription.Dispose();
		ClientMods?.Dispose();
		ClientMods = null;
		_logScope?.Dispose();
		_logScope = null;
		Assets.Dispose();
		Session?.Dispose();
		Session = null;
	}
}
