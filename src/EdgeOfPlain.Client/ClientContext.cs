using System;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Shaders;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Mods.Loading;
using SFML.Graphics;

namespace EdgeOfPlain.Client;

public sealed class ClientContext : IDisposable
{
	private bool _disposed;

	public ClientContext(
		IGameWindow window,
		UiFonts fonts,
		IRenderTarget renderTarget,
		UiSurface? ui = null,
		IRenderTarget? screenTarget = null,
		EventBus? events = null,
		ClientAssetCatalog? assets = null,
		UiThemeRegistry? themes = null,
		ShaderLoader? shaders = null)
	{
		Window = window ?? throw new ArgumentNullException(nameof(window));
		Fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
		RenderTarget = renderTarget ?? throw new ArgumentNullException(nameof(renderTarget));
		ScreenTarget = screenTarget ?? renderTarget;
		Ui = ui!;
		WorldCamera = new Camera2DState(window.Camera);
		Events = events ?? new EventBus();
		Assets = assets ?? new ClientAssetCatalog();
		Themes = themes ?? new UiThemeRegistry();
		Shaders = shaders ?? new ShaderLoader();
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

	public UiSurface Ui { get; }

	public Camera2DState WorldCamera { get; }

	public EventBus Events { get; }

	public ClientAssetCatalog Assets { get; }

	public UiThemeRegistry Themes { get; }

	public ShaderLoader Shaders { get; }

	public UiXmlLoader UiXml { get; }

	public EngineSession? Session { get; private set; }

	public EngineSession RequiredSession => Session
		?? throw new InvalidOperationException("Engine session has not been attached to ClientContext yet.");

	public void AttachSession(EngineSession session)
	{
		ArgumentNullException.ThrowIfNull(session);
		Session = session;
		Assets.AttachReader(session.Assets);
	}

	public void Exit() => Window.Close();

	public void Dispose()
	{
		if (_disposed) return;
		_disposed = true;
		Assets.Dispose();
		Session?.Dispose();
		Session = null;
	}
}
