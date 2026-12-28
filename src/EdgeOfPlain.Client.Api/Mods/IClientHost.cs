using EdgeOfPlain.Client.Input;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Hud;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Mods.Loading;

namespace EdgeOfPlain.Client.Mods;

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
