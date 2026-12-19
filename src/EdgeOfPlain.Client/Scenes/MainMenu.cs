using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Scenes;

namespace EdgeOfPlain.Client.Scenes;

public sealed class MainMenu : UiScene
{
	protected override string UiDocumentPath => "/assets/base/UI/mainMenu.ui.xml";
	private IScene _singleMenu = new SingleMenu();

	protected override void ConfigureBindings(UiBindings bindings)
	{
		bindings
			.OnClick("exit", GameContext.Exit)
			.OnClick("single", OnSingleClick);
	}

	private void OnSingleClick()
	{
		Context?.Scenes.Push(_singleMenu);
	}
}
