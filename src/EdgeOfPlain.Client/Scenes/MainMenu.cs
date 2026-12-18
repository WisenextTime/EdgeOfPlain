using System;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Layouts;
using EdgeOfPlain.Client.UI.Widgets;
using EdgeOfPlain.Client.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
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
		var background = new Panel(UiTheme.Default);
		ui.Add(background);
		background.SetStretch(new Vector2(16f));
		ui.Add(title);
		title.SetAligned(sprites, HorizontalAlignment.Right, VerticalAlignment.Top, new Vector2(48f, 32f));
		var buttons = new LinearLayout(LayoutDirection.Vertical);
		buttons.Add(CreateButton("single"));
		buttons.Add(CreateButton("multiplayer"));
		buttons.Add(CreateButton("options"));
		buttons.Add(CreateButton("mods"));
		buttons.Add(CreateButton("exit"));
		ui.Add(buttons);
		buttons.SetAligned(HorizontalAlignment.Left, VerticalAlignment.Bottom, new Vector2(160f, 70f * buttons.Children.Count),
			new Vector2(128f, 128f));
		
		ui.Resize(GameContext.Ui.SizeF);
		return;

		TextureButton CreateButton(string text, Action? onClick = null)
		{
			var button = new TextureButton(UiTheme.Default)
			{
				Name =  text,
				Text =
				{
					Text = BundlersManager.GetMessage(text),
					TextColor = ColorF.White,
					TextSize = 24,
				},
			};
			if (onClick is not null) button.Clicked += _ => onClick();
			button.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(160f, 70f));
			return button;
		}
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