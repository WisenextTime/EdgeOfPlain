using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Hud;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Client.UI.Widgets;
using EdgeOfPlain.Core.Framework.Time;

namespace EdgeOfPlain.Content.Base.UI;

public sealed class ExampleFactionHud : XmlGameHud
{
	private Label? _tickLabel;
	private Label? _actionCountLabel;
	private int _actionCount;

	public int ActionCount => _actionCount;

	protected override string DocumentPath => "/assets/base/UI/exampleHud.ui.xml";

	protected override string ThemeName => "base:example";

	protected override void ConfigureBindings(GameHudContext context, UiBindings bindings)
	{
		bindings.OnClick("exampleAction", OnExampleAction);
	}

	protected override void OnHudLoaded(GameHudContext context, UiElement container)
	{
		_tickLabel = container.Find<Label>("tickLabel");
		_actionCountLabel = container.Find<Label>("actionCountLabel");
		RefreshActionCount();
		RefreshTick(context);
	}

	protected override void OnUpdate(GameHudContext context, LogicTime time)
	{
		RefreshTick(context);
	}

	private void OnExampleAction()
	{
		_actionCount++;
		RefreshActionCount();
	}

	private void RefreshActionCount()
	{
		if (_actionCountLabel is not null)
			_actionCountLabel.Text = _actionCount.ToString();
	}

	private void RefreshTick(GameHudContext context)
	{
		if (_tickLabel is not null)
			_tickLabel.Text = $"Tick: {context.Match.Tick}";
	}
}
