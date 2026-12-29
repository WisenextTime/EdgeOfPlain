using EdgeOfPlain.Client.Api.Input;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.Api.UI.Hud;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Mods.Loading;

namespace EdgeOfPlain.Client.Api.Mods;

public interface IClientHost
{
	IGameWindow Window { get; }

	Camera2DState WorldCamera { get; }

	EventBus Events { get; }

	UiThemeRegistry Themes { get; }

	GameHudRegistry Huds { get; }

	ActionCommandRegistry Actions { get; }

	UiXmlLoader UiXml { get; }

	EngineSession? Session { get; }

	EngineSession RequiredSession { get; }

	void Exit();
}
