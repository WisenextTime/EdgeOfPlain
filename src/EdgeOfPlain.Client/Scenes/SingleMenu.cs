using EdgeOfPlain.Client.UI;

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
}
