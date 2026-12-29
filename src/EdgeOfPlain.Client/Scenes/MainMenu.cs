using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Markup;

namespace EdgeOfPlain.Client.Scenes;

public sealed class MainMenu(ClientContext client) : UiScene(client)
{
	protected override string UiDocumentPath => "/assets/client/UI/mainMenu.ui.xml";

	protected override void ConfigureBindings(UiBindings bindings)
	{
		bindings
			.OnClick("exit", Client.Exit)
			.OnClick("single", OnSingleClick);
	}

	private void OnSingleClick()
	{
		Context?.Scenes.Push(new SingleMenu(Client));
	}
}
