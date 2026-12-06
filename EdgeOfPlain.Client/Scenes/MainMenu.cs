using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Widgets;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Localizations;
using SFML.System;

namespace EdgeOfPlain.Client.Scenes;

public class MainMenu : Scene
{
	private SpriteBatch? _sprites;
	private UiRoot? _ui;

	public override void Enter(SceneContext context)
	{
		var sprites = new SpriteBatch(GameContext.Ui);
		_sprites = sprites;

		var ui = new UiRoot();
		_ui = ui;

		var title = new Label(BundlersManager.GetMessage("game-title"))
		{
			TextSize = 96,
			TextColor = ColorF.Black,
			Outline = new TextOutline(10, ColorF.White),
		};

		ui.Add(title);
		title.SetAligned(sprites, HorizontalAlignment.Center, VerticalAlignment.Top, new Vector2(24f, 16f));
		
		ui.Resize(GameContext.Ui.SizeF);
	}
	public override bool HandleInput(IInputState input)
	{
		if (_ui is not null)
		{
			var pointer = GameContext.Ui.WindowToUi(input.MousePosition);
			_ui.UpdatePointer(new PointerInput(
				pointer,
				input.IsMouseButtonDown(MouseButton.Left),
				input.WasMouseButtonPressed(MouseButton.Left),
				input.WasMouseButtonReleased(MouseButton.Left)));
		}
		return true;
	}
	
	public override void Draw(RenderTime time)
	{
		var window = GameContext.Window;
		window.ResetCamera();
		window.Clear(ColorF.Black);

		var ui = GameContext.Ui;
		ui.Sync(new Vector2u((uint)window.Size.Width, (uint)window.Size.Height));
		ui.ClearTransparent();

		if (_sprites is null) return;

		_sprites.Begin();
		_ui?.Draw(_sprites);
		_sprites.End();
		ui.Compose(GameContext.ScreenTarget);
	}
}