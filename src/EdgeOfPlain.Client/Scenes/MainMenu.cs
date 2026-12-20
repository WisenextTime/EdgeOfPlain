using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Scenes;

namespace EdgeOfPlain.Client.Scenes;

public sealed class MainMenu(ClientContext client) : UiScene(client)
{
	protected override string UiDocumentPath => "/assets/client/UI/mainMenu.ui.xml";
	private readonly IScene _singleMenu = new SingleMenu(client);

	protected override void ConfigureBindings(UiBindings bindings)
	{
		bindings
			.OnClick("exit", Client.Exit)
			.OnClick("single", OnSingleClick);
	}

	private void OnSingleClick()
	{
		Context?.Scenes.Push(_singleMenu);
	}
}
