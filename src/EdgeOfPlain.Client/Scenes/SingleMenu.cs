using EdgeOfPlain.Client.UI;

namespace EdgeOfPlain.Client.Scenes;

public class SingleMenu : UiScene
{
	protected override string UiDocumentPath => "/assets/base/UI/singleMenu.ui.xml";

	protected override bool OnUnhandledPointer(in PointerInput pointer)
	{
		if (!pointer.Pressed) return false;
		Context?.Scenes.Pop();
		return true;
	}
}