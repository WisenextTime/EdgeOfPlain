using System;
using System.IO;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using Microsoft.Extensions.Logging;
using SFML.System;

namespace EdgeOfPlain.Client.UI;

public abstract class UiScene : Scene
{
	private Vector2 _lastUiSize;
	private bool _handledInputThisFrame;
#if DEBUG
	private FileSystemWatcher? _watcher;
	private volatile bool _reloadPending;
	private long _reloadAfterTicks;
#endif

	protected SceneContext? Context { get; private set; }

	protected UiRoot Ui { get; } = new();

	protected SpriteBatch? Sprites { get; private set; }

	protected UiBindings Bindings { get; } = new();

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
		Sprites = new SpriteBatch(GameContext.Ui);
		ReloadUi();
		StartHotReloadWatcher();
	}

	protected void ReloadUi()
	{
		Bindings.Clear();
		ConfigureBindings(Bindings);

		if (UiDocumentPath is { } path)
		{
			UiXmlLoader.LoadAssetInto(Ui, path, Bindings, measureBatch: Sprites);
		}
		else
		{
			Ui.Clear();
			BuildUi(Ui);
		}

		_lastUiSize = GameContext.Ui.SizeF;
		Ui.Resize(_lastUiSize);
		OnUiLoaded(Ui);
	}

	public override void Update(LogicTime time, IInputState input)
	{
#if DEBUG
		if (_reloadPending && Environment.TickCount64 >= _reloadAfterTicks)
		{
			_reloadPending = false;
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
#endif
	}

	public override bool HandleInput(IInputState input)
	{
		_handledInputThisFrame = true;

		var pointerPosition = GameContext.Ui is { } ui
			? ui.WindowToUi(input.MousePosition)
			: input.MousePosition;
		var pointer = new PointerInput(
			pointerPosition,
			input.IsMouseButtonDown(MouseButton.Left),
			input.WasMouseButtonPressed(MouseButton.Left),
			input.WasMouseButtonReleased(MouseButton.Left));

		Ui.UpdatePointer(pointer);

		if (Ui.LastPointerResult == PointerResult.Handled) return true;

		var handled = OnUnhandledPointer(pointer);
		return handled || Ui.LastPointerResult == PointerResult.Unhandled || BlocksInput;
	}

	public override void Draw(RenderTime time)
	{
		var window = GameContext.Window;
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

		var ui = GameContext.Ui;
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
		ui.Compose(GameContext.ScreenTarget);
	}

	public override void Exit()
	{
#if DEBUG
		_watcher?.Dispose();
		_watcher = null;
#endif
		Sprites?.Dispose();
		Sprites = null;
		Ui.ResetTooltip();
		_handledInputThisFrame = false;
		Context = null;
	}

	private void StartHotReloadWatcher()
	{
#if DEBUG
		if (UiDocumentPath is not { } assetPath) return;

		var devPath = UiXmlLoader.TryResolveDevFilePath(assetPath);
		if (devPath is null) return;

		var directory = Path.GetDirectoryName(devPath);
		var fileName = Path.GetFileName(devPath);
		if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(fileName)) return;

		var watcher = new FileSystemWatcher(directory, fileName)
		{
			NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
		};

		void Schedule(object _, FileSystemEventArgs __)
		{
			_reloadAfterTicks = Environment.TickCount64 + 80;
			_reloadPending = true;
		}

		watcher.Changed += Schedule;
		watcher.Created += Schedule;
		watcher.Renamed += Schedule;
		watcher.EnableRaisingEvents = true;
		_watcher = watcher;
#endif
	}
}
