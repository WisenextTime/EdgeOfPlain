using System;
using System.Collections.Generic;
using System.Numerics;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Hud;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using SFML.System;

namespace EdgeOfPlain.Client.Scenes;

public class GameScene : Scene
{
	private readonly ClientContext _client;
	private WorldKey _currentWorld = WorldKey.Invalid;
	private readonly MatchSession _session;

	// Coming soon, maybe...
	private readonly bool _isMultiWorld;

	private SceneContext? _context;
	private readonly MatchLoop _loop;
	private readonly MatchSessionHudView _matchView;
	private MapRenderPipeline? _pipeline;
	private bool _subscribed;
	private bool _exited;

	private readonly UiRoot _hudRoot = new();
	private readonly List<IGameHudOverlay> _activeOverlays = [];
	private SpriteBatch? _hudSprites;
	private IGameHud? _activeHud;
	private GameHudContext? _hudContext;
	private string? _explicitHudKey;
	private string? _resolvedHudKey;
	private string? _resolvedFactionId;
	private GameWorld? _notifiedWorld;
	private GameMap? _notifiedMap;
	private PlayerData? _notifiedLocalPlayer;
	private Vector2 _lastUiSize;
	private bool _handledHudInputThisFrame;

	public GameScene(ClientContext client, MatchSession session, bool multiWorld = false, string? hudKey = null)
	{
		if (multiWorld) throw new NotImplementedException("The multiworld has not been implemented.");
		_client = client ?? throw new ArgumentNullException(nameof(client));
		_session = session ?? throw new ArgumentNullException(nameof(session));
		_isMultiWorld = multiWorld;
		_explicitHudKey = hudKey;
		_loop = new MatchLoop(_session);
		_matchView = new MatchSessionHudView(_session, _loop);
		if (_isMultiWorld) _currentWorld = WorldKey.Primary;
	}

	public string? HudKey => _resolvedHudKey;

	public UiRoot HudRoot => _hudRoot;

	public PlayerData? LocalPlayer => _matchView.LocalPlayer;

	public FactionDef? LocalFaction => _matchView.LocalFaction;

	public IReadOnlyList<MatchPlayerInfo> Players => _matchView.Players;

	public IGameHud? ActiveHud => _activeHud;

	public void SetHudKey(string? hudKey)
	{
		_explicitHudKey = hudKey;
		if (_context is not null) RebuildHud();
	}

	public override void Enter(SceneContext context)
	{
		_context = context;
		_exited = false;
		if (!_subscribed)
		{
			_session.Client.Synchronized += OnSynchronized;
			_subscribed = true;
		}

		_hudSprites = new SpriteBatch(_client.Ui, _client.Assets, _client.Fonts);
		RebuildHud();
	}

	public override void Update(LogicTime time, IInputState input)
	{
		_loop.Poll();
		_loop.Step(time);

		var nextHudKey = _client.Huds.ResolveHudKey(_matchView, _explicitHudKey);
		var nextFactionId = _matchView.LocalFactionId;
		if (!string.Equals(nextHudKey, _resolvedHudKey, StringComparison.OrdinalIgnoreCase) ||
		    !string.Equals(nextFactionId, _resolvedFactionId, StringComparison.Ordinal))
			RebuildHud();

		NotifyMatchStateIfChanged();

		if (_hudContext is not null)
		{
			_activeHud?.Update(_hudContext, time);
			foreach (var overlay in _activeOverlays)
				overlay.Update(_hudContext, time);
		}
	}

	public override bool HandleInput(IInputState input)
	{
		_handledHudInputThisFrame = true;

		if (_hudContext is not null)
		{
			for (var i = _activeOverlays.Count - 1; i >= 0; i--)
			{
				if (_activeOverlays[i].HandleInput(_hudContext, input))
					return true;
			}

			if (_activeHud?.HandleInput(_hudContext, input) == true)
				return true;
		}

		var pointerPosition = _client.Ui.WindowToUi(input.MousePosition);
		var pointer = new PointerInput(
			pointerPosition,
			input.IsMouseButtonDown(MouseButton.Left),
			input.WasMouseButtonPressed(MouseButton.Left),
			input.WasMouseButtonReleased(MouseButton.Left),
			input.ScrollDelta);

		_hudRoot.UpdatePointer(pointer);

		return _hudRoot.LastPointerResult == PointerResult.Handled;
	}

	public override void Draw(RenderTime time)
	{
		_loop.Poll();
		_loop.Step(GameLoop.DefaultFixedStep);
		EnsurePipeline();

		var nextHudKey = _client.Huds.ResolveHudKey(_matchView, _explicitHudKey);
		var nextFactionId = _matchView.LocalFactionId;
		if (!string.Equals(nextHudKey, _resolvedHudKey, StringComparison.OrdinalIgnoreCase) ||
		    !string.Equals(nextFactionId, _resolvedFactionId, StringComparison.Ordinal))
			RebuildHud();

		NotifyMatchStateIfChanged();

		if (_pipeline is not null)
		{
			var camera = _client.WorldCamera.Evaluate((float)time.Alpha);
			_client.Window.Camera = camera;
			_pipeline.Begin(camera);
			_pipeline.End();
		}

		if (_handledHudInputThisFrame)
		{
			_hudRoot.UpdateTooltip((float)time.FrameDelta);
			_handledHudInputThisFrame = false;
		}
		else
		{
			_hudRoot.ResetTooltip();
		}

		if (_hudSprites is null) return;

		var ui = _client.Ui;
		var windowSize = _client.Window.Size;
		if (windowSize is { Width: > 0, Height: > 0 })
			ui.Sync(new Vector2u((uint)windowSize.Width, (uint)windowSize.Height));

		if (ui.SizeF != _lastUiSize)
		{
			_lastUiSize = ui.SizeF;
			_hudRoot.Resize(_lastUiSize);
		}

		ui.ClearTransparent();
		_hudSprites.Begin();
		_hudRoot.Draw(_hudSprites);
		_hudSprites.End();
		ui.Compose(_client.ScreenTarget);
	}

	public override void Exit()
	{
		if (_exited) return;
		_exited = true;

		if (_subscribed)
		{
			_session.Client.Synchronized -= OnSynchronized;
			_subscribed = false;
		}

		DisposeHud();

		_hudSprites?.Dispose();
		_hudSprites = null;
		_hudRoot.ResetTooltip();
		_handledHudInputThisFrame = false;

		_pipeline?.Dispose();
		_pipeline = null;
		_loop.Dispose();
		_session.Dispose();
		_context = null;
	}

	private void OnSynchronized()
	{
		_pipeline?.Dispose();
		_pipeline = null;

		if (_hudContext is not null)
		{
			_activeHud?.OnWorldSynchronized(_hudContext);
			foreach (var overlay in _activeOverlays)
				overlay.OnWorldSynchronized(_hudContext);
		}
	}

	private void RebuildHud()
	{
		DisposeHud();

		_resolvedHudKey = _client.Huds.ResolveHudKey(_matchView, _explicitHudKey);
		_resolvedFactionId = _matchView.LocalFactionId;
		var localFaction = _matchView.LocalFaction;

		var hudLayer = new UiElement { Name = "hudLayer" };
		hudLayer.SetStretch(Vector2.Zero);
		var overlayLayer = new UiElement { Name = "hudOverlayLayer" };
		overlayLayer.SetStretch(Vector2.Zero);
		_hudRoot.Add(hudLayer, overlayLayer);

		UiTheme? resolvedTheme = null;
		if (localFaction?.ResolveThemeKey() is { } factionThemeKey &&
		    _client.Themes.TryGet(factionThemeKey, out var factionTheme))
		{
			resolvedTheme = factionTheme;
		}
		else if (_client.Themes.TryGetDefault(out var defaultTheme))
		{
			resolvedTheme = defaultTheme;
		}

		_hudRoot.Icons = _client.Session?.Content.Icons;
		if (resolvedTheme is not null) _hudRoot.TooltipOverlay.ApplyTheme(resolvedTheme);

		var hudContext = new GameHudContext(
			_client,
			_matchView,
			_context,
			_hudRoot,
			hudLayer,
			_hudSprites,
			_resolvedHudKey,
			resolvedTheme);
		_hudContext = hudContext;

		if (!string.IsNullOrWhiteSpace(_resolvedHudKey) &&
		    _client.Huds.TryResolveHud(_resolvedHudKey, out var factory, fallbackToDefault: false))
		{
			_activeHud = factory(hudContext);
		}
		else if (string.IsNullOrWhiteSpace(_explicitHudKey) &&
		         string.IsNullOrWhiteSpace(_resolvedHudKey) &&
		         localFaction?.ResolveHudXmlPath() is { } hudXmlPath)
		{
			_activeHud = new AssetXmlGameHud(hudXmlPath.FullName, localFaction.ResolveThemeKey());
		}
		else if (_client.Huds.TryResolveHud(GameHudRegistry.DefaultKey, out var defaultFactory))
		{
			_activeHud = defaultFactory(hudContext);
		}

		_activeHud?.Build(hudContext);

		foreach (var entry in _client.Huds.GetOverlays())
		{
			var overlay = entry.Factory(hudContext);
			if (!overlay.IsActive(hudContext))
			{
				overlay.Dispose();
				continue;
			}

			var container = new UiElement { Name = $"overlay:{entry.Id}" };
			container.SetStretch(Vector2.Zero);
			overlayLayer.Add(container);
			overlay.Build(hudContext, container);
			_activeOverlays.Add(overlay);
		}

		var windowSize = _client.Window.Size;
		if (windowSize.Width > 0 && windowSize.Height > 0)
			_client.Ui.Sync(new Vector2u((uint)windowSize.Width, (uint)windowSize.Height));

		_lastUiSize = _client.Ui.SizeF;
		_hudRoot.Resize(_lastUiSize);

		_notifiedWorld = _matchView.World;
		_notifiedMap = _matchView.GameMap;
		_notifiedLocalPlayer = _matchView.LocalPlayer;
	}

	private void NotifyMatchStateIfChanged()
	{
		if (_hudContext is null) return;

		var world = _matchView.World;
		var map = _matchView.GameMap;
		var localPlayer = _matchView.LocalPlayer;

		if (ReferenceEquals(world, _notifiedWorld) &&
		    ReferenceEquals(map, _notifiedMap) &&
		    ReferenceEquals(localPlayer, _notifiedLocalPlayer))
			return;

		var becameReady =
			(world is not null && !ReferenceEquals(world, _notifiedWorld)) ||
			(map is not null && !ReferenceEquals(map, _notifiedMap)) ||
			(localPlayer is not null && !ReferenceEquals(localPlayer, _notifiedLocalPlayer));

		_notifiedWorld = world;
		_notifiedMap = map;
		_notifiedLocalPlayer = localPlayer;

		if (!becameReady) return;

		_activeHud?.OnWorldSynchronized(_hudContext);
		foreach (var overlay in _activeOverlays)
			overlay.OnWorldSynchronized(_hudContext);
	}

	private void DisposeHud()
	{
		for (var i = _activeOverlays.Count - 1; i >= 0; i--)
			_activeOverlays[i].Dispose();
		_activeOverlays.Clear();

		_activeHud?.Dispose();
		_activeHud = null;
		_hudContext = null;
		_notifiedWorld = null;
		_notifiedMap = null;
		_notifiedLocalPlayer = null;
		_hudRoot.Clear();
	}

	private void EnsurePipeline()
	{
		if (_pipeline is null && _session.GameMap is { } map)
		{
			_pipeline = new MapRenderPipeline(map, _client);
			_client.WorldCamera.Reset(new Camera2D(new Vector2(map.Bounds.Width / 2f, map.Bounds.Height / 2f)));
		}
	}
}
