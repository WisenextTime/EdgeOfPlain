using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Markup;

namespace EdgeOfPlain.Client.Scenes;

public class SingleMenu(ClientContext client) : UiScene(client)
{
	protected override string UiDocumentPath => "/assets/client/UI/singleMenu.ui.xml";

	protected override bool OnUnhandledPointer(in PointerInput pointer)
	{
		if (!pointer.Pressed) return false;
		Context?.Scenes.Pop();
		return true;
	}

	protected override void ConfigureBindings(UiBindings bindings)
	{
		bindings.OnClick("skirmish", OnSkirmishClick);
	}
	
	private void OnSkirmishClick()
	{
		Context?.Scenes.Replace(new SkirmishRoom(Client, new SessionContext(SessionType.Single, "Player")));
	}
}
