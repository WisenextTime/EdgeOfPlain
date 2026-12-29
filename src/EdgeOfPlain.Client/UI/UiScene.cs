using System;
using System.Numerics;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using Microsoft.Extensions.Logging;
using SFML.System;

namespace EdgeOfPlain.Client.UI;

public abstract class UiScene(ClientContext client) : Scene
{
	private Vector2 _lastUiSize;
	private bool _handledInputThisFrame;
	private UiDevHotReloader? _hotReloader;
	private UiBindings _bindings = new();

	protected ClientContext Client { get; } = client ?? throw new ArgumentNullException(nameof(client));

	protected SceneContext? Context { get; private set; }

	protected UiRoot Ui { get; } = new();

	protected SpriteBatch? Sprites { get; private set; }

	protected UiBindings Bindings => _bindings;

	protected virtual string? UiDocumentPath => null;

	protected virtual ColorF? ClearColor => null;

	protected virtual bool BlocksInput => true;

	protected virtual void ConfigureBindings(UiBindings bindings)
	{
	}

	protected virtual void BuildUi(UiRoot ui)
	{
	}

	protected virtual void OnUiLoaded(UiRoot ui)
	{
	}

	protected virtual bool OnUnhandledPointer(in PointerInput pointer) => false;

	public override void Enter(SceneContext context)
	{
		Context = context;
		Sprites = new SpriteBatch(Client.Ui, Client.Assets, Client.Fonts);
		ReloadUi();
		_hotReloader = UiDevHotReloader.TryCreate(UiDocumentPath);
	}

	protected void ReloadUi()
	{
		var nextBindings = new UiBindings();
		ConfigureBindings(nextBindings);

		if (UiDocumentPath is { } path)
		{
			// Keep previous tree and bindings intact if loading/parsing/binding fails.
			Client.UiXml.LoadAssetInto(Ui, path, nextBindings, measureBatch: Sprites);
			_bindings = nextBindings;
		}
		else
		{
			_bindings = nextBindings;
			Ui.Clear();
			Ui.Icons = Client.Session?.Content.Icons;
			if (Client.Themes.TryGetDefault(out var theme)) Ui.TooltipOverlay.ApplyTheme(theme);
			BuildUi(Ui);
		}
		_lastUiSize = Client.Ui.SizeF;
		Ui.Resize(_lastUiSize);
		OnUiLoaded(Ui);
	}

	public override void Update(LogicTime time, IInputState input)
	{
		if (_hotReloader?.Poll() == true)
		{
			try
			{
				ReloadUi();
				LogUtils.Logger(GetType()).LogInformation("Hot-reloaded UI document '{Path}'.", UiDocumentPath);
			}
			catch (Exception ex)
			{
				LogUtils.Logger(GetType()).LogError("Failed to hot-reload UI document '{Path}': {Error}",
					UiDocumentPath, ex.Message);
			}
		}
	}

	public override bool HandleInput(IInputState input)
	{
		_handledInputThisFrame = true;

		var pointerPosition = Client.Ui is { } ui
			? ui.WindowToUi(input.MousePosition)
			: input.MousePosition;
		var pointer = new PointerInput(
			pointerPosition,
			input.IsMouseButtonDown(MouseButton.Left),
			input.WasMouseButtonPressed(MouseButton.Left),
			input.WasMouseButtonReleased(MouseButton.Left),
			input.ScrollDelta);

		Ui.UpdatePointer(pointer);

		if (Ui.LastPointerResult == PointerResult.Handled) return true;

		var handled = OnUnhandledPointer(pointer);
		return handled || Ui.LastPointerResult == PointerResult.Unhandled || BlocksInput;
	}

	public override void Draw(RenderTime time)
	{
		var window = Client.Window;
		window.ResetCamera();
		if (ClearColor is { } clearColor) window.Clear(clearColor);

		if (_handledInputThisFrame)
		{
			Ui.UpdateTooltip((float)time.FrameDelta);
			_handledInputThisFrame = false;
		}
		else
		{
			Ui.ResetTooltip();
		}

		if (Sprites is null) return;

		var ui = Client.Ui;
		ui.Sync(new Vector2u((uint)window.Size.Width, (uint)window.Size.Height));

		if (ui.SizeF != _lastUiSize)
		{
			_lastUiSize = ui.SizeF;
			Ui.Resize(_lastUiSize);
		}

		ui.ClearTransparent();

		Sprites.Begin();
		Ui.Draw(Sprites);
		Sprites.End();
		ui.Compose(Client.ScreenTarget);
	}

	public override void Exit()
	{
		_hotReloader?.Dispose();
		_hotReloader = null;
		Sprites?.Dispose();
		Sprites = null;
		Ui.ResetTooltip();
		_handledInputThisFrame = false;
		Context = null;
	}
}
