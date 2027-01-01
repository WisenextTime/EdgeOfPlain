using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Client.Api.Input;
using EdgeOfPlain.Client.Input;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Rendering.Particles;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.Api.UI.Hud;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using SFML.System;

namespace EdgeOfPlain.Client.Scenes;

public class GameScene : Scene
{
	public const float DefaultMinZoom = 0.25f;
	public const float DefaultMaxZoom = 4f;
	public const float DefaultZoomStepFactor = 1.15f;
	public const float BoxSelectDragThreshold = 4f;
	public const float RightClickDragThreshold = 4f;
	private const float DefaultClickSelectRadius = 20f;
	private static readonly Fixed64 _stepDuration = GameLoop.DefaultFixedStep;

	private static readonly QueryDescription _selectableUnitQuery =
		new QueryDescription().WithAll<TransformComponent, HealthComponent, OwnerComponent>();

	private readonly ClientContext _client;
	private WorldKey _currentWorld = WorldKey.Invalid;
	private readonly MatchSession _session;

	// Coming soon, maybe...
	private readonly bool _isMultiWorld;

	private SceneContext? _context;
	private readonly MatchLoop _loop;
	private readonly MatchSessionHudView _matchView;
	private readonly WorldSelectionRenderer _selectionRenderer;
	private readonly FogOfWarRenderer _fogRenderer;
	private readonly UnitRenderer _unitRenderer = new();
	private readonly ProjectileRenderer _projectileRenderer = new();
	private readonly ParticleSystem _particles = new();
	private SimulationRenderClock _renderClock = new(_stepDuration);
	private MapRenderPipeline? _pipeline;
	private float _mapRenderTime;
	private SpriteBatch? _worldSprites;
	private bool _subscribed;
	private bool _exited;
	private bool _cameraInitialized;
	private bool _isPanningCamera;
	private bool _rightPanDragged;
	private Vector2 _rightPanStartScreen;
	private Vector2 _lastPanScreenPosition;
	private bool _isBoxSelecting;
	private Vector2 _selectionStartScreen;
	private Vector2 _selectionCurrentScreen;
	private Vector2 _selectionStartWorld;
	private Vector2 _selectionCurrentWorld;

	private readonly List<UnitId> _selectedUnits = [];
	private readonly List<TriggeredAction> _triggeredActions = [];
	private readonly UiRoot _hudRoot = new();
	private readonly List<IGameHudOverlay> _activeOverlays = [];
	private SpriteBatch? _hudSprites;
	private IGameHud? _activeHud;
	private GameHudContext? _hudContext;
	private string? _explicitHudKey;
	private string? _checkedExplicitHudKey;
	private string? _resolvedHudKey;
	private string? _resolvedFactionId;
	private bool _resolvedSandboxMode;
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
		_selectionRenderer = new WorldSelectionRenderer(_client.RenderTarget);
		_fogRenderer = new FogOfWarRenderer(_client.RenderTarget);
		if (_isMultiWorld) _currentWorld = WorldKey.Primary;
	}

	public float MinZoom => ComputeMinZoom(GetViewportSize());

	public float MaxZoom { get; set; } = DefaultMaxZoom;

	public float ZoomStepFactor { get; set; } = DefaultZoomStepFactor;

	public IReadOnlyList<UnitId> SelectedUnits => _selectedUnits;

	public bool IsBoxSelecting => _isBoxSelecting;

	public bool IsPanningCamera => _isPanningCamera;

	public RectangleF? SelectionBoxWorld
		=> _isBoxSelecting && IsBoxDrag()
			? NormalizeRect(_selectionStartWorld, _selectionCurrentWorld)
			: null;

	public string? HudKey => _resolvedHudKey;

	public UiRoot HudRoot => _hudRoot;

	public PlayerData? LocalPlayer => _matchView.LocalPlayer;

	public FactionDef? LocalFaction => _matchView.LocalFaction;

	public IReadOnlyList<MatchPlayerInfo> Players => _matchView.Players;

	public IGameHud? ActiveHud => _activeHud;

	internal Fixed64 RenderAlpha => _renderClock.Alpha;

	public void ClearSelection() => _selectedUnits.Clear();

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
		_worldSprites = new SpriteBatch(_client.RenderTarget, _client.Assets, _client.Fonts);
		EnsureCameraInitialized();
		RebuildHud();
	}

	public override void Update(LogicTime time, IInputState input)
	{
		PumpMatch(time.Delta);
		EnsureCameraInitialized();
		EnsureCameraClamped();
		PruneSelectedUnits();

		EnsureHudUpToDate();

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

		var hudHandled = _hudRoot.LastPointerResult == PointerResult.Handled;
		if (_loop.World is null && _session.GameMap is null)
			return hudHandled;

		EnsureCameraInitialized();
		EnsureCameraClamped();

		var worldHandled = false;

		if (!hudHandled && input.ScrollDelta != 0f)
		{
			HandleCameraZoom(input);
			worldHandled = true;
		}

		worldHandled |= HandleCameraPan(input, hudHandled);
		worldHandled |= HandleBoxSelection(input, hudHandled);

		if (_loop.World is not null && _client.KeyBindings.Evaluate(input, _triggeredActions) > 0)
		{
			PruneSelectedUnits();
			var pointerWorld = ScreenToWorld(input.MousePosition);

			for (var i = 0; i < _triggeredActions.Count; i++)
			{
				var triggered = _triggeredActions[i];
				if (hudHandled && triggered.Chord.Device == InputDeviceKind.Mouse) continue;

				var actionContext = new GameActionContext(
					triggered.ActionId,
					triggered.Trigger,
					_client,
					_matchView,
					input,
					_selectedUnits,
					input.MousePosition,
					pointerWorld);

				if (_client.Actions.TryDispatch(actionContext))
					worldHandled = true;
			}
		}

		return hudHandled || worldHandled;
	}

	public override void Draw(RenderTime time)
	{
		PumpMatch(_stepDuration);
		var alpha = _renderClock.Advance(time.FrameDelta);
		EnsurePipeline();
		EnsureCameraClamped();

		EnsureHudUpToDate();

		NotifyMatchStateIfChanged();

		if (_pipeline is not null)
		{
			_mapRenderTime += (float)time.FrameDelta;
			var camera = _client.WorldCamera.Evaluate((float)time.Alpha);
			_client.Window.Camera = camera;
			_pipeline.Begin(camera, _mapRenderTime);
			_pipeline.End();

			if (_loop.World is { } world && _worldSprites is not null)
			{
				world.TryGetService<FogOfWarService>(out var fog);
				var viewerPlayerId = _matchView.LocalPlayerId ?? -1;
				var frameDelta = (float)time.FrameDelta;

				_particles.Update(frameDelta);
				_worldSprites.Begin(camera);
				_unitRenderer.DrawUnits(_worldSprites, world, alpha, stepDuration: _stepDuration, fog: fog, viewerPlayerId: viewerPlayerId);
				_projectileRenderer.DrawProjectiles(_worldSprites, world, alpha, fog: fog, viewerPlayerId: viewerPlayerId, particles: _particles, frameDelta: frameDelta);
				_particles.Draw(_worldSprites, world, fog, viewerPlayerId);
				_worldSprites.End();

				_fogRenderer.Draw(camera, world, fog, viewerPlayerId);
			}

			_selectionRenderer.Draw(camera, _loop.World, _selectedUnits, SelectionBoxWorld, alpha);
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
		_worldSprites?.Dispose();
		_worldSprites = null;
		_hudRoot.ResetTooltip();
		_handledHudInputThisFrame = false;

		_pipeline?.Dispose();
		_pipeline = null;
		_unitRenderer.Reset();
		_projectileRenderer.Reset();
		_particles.Reset();
		_fogRenderer.Dispose();
		_selectionRenderer.Dispose();
		_selectedUnits.Clear();
		_isBoxSelecting = false;
		_isPanningCamera = false;
		_rightPanDragged = false;
		_cameraInitialized = false;
		_renderClock.Reset();
		_loop.Dispose();
		_session.Dispose();
		_context = null;
	}

	private void OnSynchronized()
	{
		_pipeline?.Dispose();
		_pipeline = null;
		_unitRenderer.Reset();
		_projectileRenderer.Reset();
		_particles.Reset();
		_fogRenderer.Reset();
		_selectionRenderer.Reset();
		_selectedUnits.Clear();
		_isBoxSelecting = false;
		_isPanningCamera = false;
		_rightPanDragged = false;
		_cameraInitialized = false;
		_renderClock.Reset();

		if (_hudContext is not null)
		{
			_activeHud?.OnWorldSynchronized(_hudContext);
			foreach (var overlay in _activeOverlays)
				overlay.OnWorldSynchronized(_hudContext);
		}
	}

	private int PumpMatch(Fixed64 delta)
	{
		_loop.Poll();
		var advanced = _loop.Step(delta);
		if (advanced > 0) _renderClock.RecordSteps(advanced);
		return advanced;
	}

	private void RebuildHud()
	{
		DisposeHud();

		_resolvedHudKey = _client.Huds.ResolveHudKey(_matchView, _explicitHudKey);
		_checkedExplicitHudKey = _explicitHudKey;
		_resolvedFactionId = _matchView.LocalFactionId;
		_resolvedSandboxMode = _matchView.IsSandboxMode;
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
			resolvedTheme,
			_selectedUnits);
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
		if (windowSize is { Width: > 0, Height: > 0 })
			_client.Ui.Sync(new Vector2u((uint)windowSize.Width, (uint)windowSize.Height));

		_lastUiSize = _client.Ui.SizeF;
		_hudRoot.Resize(_lastUiSize);

		_notifiedWorld = _matchView.World;
		_notifiedMap = _matchView.GameMap;
		_notifiedLocalPlayer = _matchView.LocalPlayer;
	}

	private void EnsureHudUpToDate()
	{
		var nextFactionId = _matchView.LocalFactionId;
		var nextSandboxMode = _matchView.IsSandboxMode;
		if (_client.Huds.ActiveHudKeyResolver is null &&
		    _hudContext is not null &&
		    string.Equals(_explicitHudKey, _checkedExplicitHudKey, StringComparison.Ordinal) &&
		    string.Equals(nextFactionId, _resolvedFactionId, StringComparison.Ordinal) &&
		    nextSandboxMode == _resolvedSandboxMode)
			return;

		var nextHudKey = _client.Huds.ResolveHudKey(_matchView, _explicitHudKey);
		_checkedExplicitHudKey = _explicitHudKey;
		if (!string.Equals(nextHudKey, _resolvedHudKey, StringComparison.OrdinalIgnoreCase) ||
		    !string.Equals(nextFactionId, _resolvedFactionId, StringComparison.Ordinal) ||
		    nextSandboxMode != _resolvedSandboxMode)
			RebuildHud();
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
			EnsureCameraInitialized();
		}
	}

	private void EnsureCameraInitialized()
	{
		if (_cameraInitialized || _session.GameMap is not { } map) return;

		var center = ResolveInitialCameraCenter(map);
		_client.WorldCamera.Reset(ClampCamera(new Camera2D(center), GetViewportSize()));
		_cameraInitialized = true;
	}

	private Vector2 ResolveInitialCameraCenter(GameMap map)
	{
		var localPlayerId = _matchView.LocalPlayerId;

		if (localPlayerId is { } playerId)
		{
			if (TryFindSpawnActionPosition(map, playerId, out var spawnPos))
				return spawnPos;

			if (_loop.World is { } world && TryFindFirstOwnedUnitPosition(world, playerId, out var unitPos))
				return unitPos;
		}

		return new Vector2(
			map.Bounds.X + map.Bounds.Width / 2f,
			map.Bounds.Y + map.Bounds.Height / 2f);
	}

	private static bool TryFindSpawnActionPosition(GameMap map, int playerId, out Vector2 position)
	{
		position = default;

		var triggers = map.Triggers;
		for (var i = 0; i < triggers.Count; i++)
		{
			var actions = triggers[i].Actions;
			for (var j = 0; j < actions.Count; j++)
			{
				if (actions[j] is PlayerSpawnPointActionDef playerSpawn &&
				    playerSpawn.Owner == playerId &&
				    TryFindPointRegion(map, playerSpawn.At, out position))
					return true;
			}
		}

		for (var i = 0; i < triggers.Count; i++)
		{
			var actions = triggers[i].Actions;
			for (var j = 0; j < actions.Count; j++)
			{
				if (actions[j] is SpawnUnitActionDef spawnUnit &&
				    spawnUnit.Owner == playerId &&
				    TryFindPointRegion(map, spawnUnit.At, out position))
					return true;
			}
		}

		return false;
	}

	private static bool TryFindPointRegion(GameMap map, string regionId, out Vector2 position)
	{
		var regions = map.Regions;
		for (var i = 0; i < regions.Count; i++)
		{
			if (string.Equals(regions[i].Id, regionId, StringComparison.Ordinal) &&
			    regions[i].Shape is PointRegionShapeDef point)
			{
				position = new Vector2((float)point.Position.X, (float)point.Position.Y);
				return true;
			}
		}

		position = default;
		return false;
	}

	private static bool TryFindFirstOwnedUnitPosition(GameWorld world, int playerId, out Vector2 position)
	{
		position = default;
		var found = false;
		var bestUnit = default(UnitId);
		var bestPos = default(Vector2);

		world.World.Query(in _selectableUnitQuery,
			(Entity entity, ref TransformComponent transform, ref HealthComponent health, ref OwnerComponent owner) =>
			{
				if (health.Health <= 0 || owner.PlayerId != playerId) return;
				if (!world.Units.TryGet(entity, out var unitId)) return;
				if (found && unitId.Value >= bestUnit.Value) return;

				found = true;
				bestUnit = unitId;
				bestPos = new Vector2((float)transform.Position.X, (float)transform.Position.Y);
			});

		if (!found) return false;
		position = bestPos;
		return true;
	}

	private void EnsureCameraClamped()
	{
		if (!_cameraInitialized || _session.GameMap is null) return;

		var viewport = GetViewportSize();
		if (viewport is not { X: > 0f, Y: > 0f }) return;

		var current = _client.WorldCamera.Current;
		var clamped = ClampCamera(current, viewport);
		if (clamped != current)
			_client.WorldCamera.Set(clamped);
	}

	private float ComputeMinZoom(Vector2 viewport)
	{
		if (_session.GameMap is { Bounds: { Width: > 0f, Height: > 0f } bounds } &&
		    viewport is { X: > 0f, Y: > 0f })
		{
			var fitZoom = MathF.Min(viewport.X / bounds.Width, viewport.Y / bounds.Height);
			return MathF.Max(Camera2D.MinZoom, fitZoom);
		}

		return MathF.Max(Camera2D.MinZoom, DefaultMinZoom);
	}

	private void HandleCameraZoom(IInputState input)
	{
		var camera = _client.WorldCamera.Current;
		var viewport = GetViewportSize();
		var minZoom = ComputeMinZoom(viewport);
		var maxZoom = MathF.Max(minZoom, MaxZoom);
		var factor = MathF.Pow(ZoomStepFactor, input.ScrollDelta);
		var nextZoom = Math.Clamp(camera.Zoom * factor, minZoom, maxZoom);
		if (MathF.Abs(nextZoom - camera.Zoom) <= float.Epsilon) return;

		var anchorWorld = viewport is { X: > 0f, Y: > 0f }
			? camera.ScreenToWorld(input.MousePosition, viewport)
			: camera.Position;
		var nextCamera = camera with { Zoom = nextZoom };

		if (viewport is { X: > 0f, Y: > 0f })
		{
			var nextWorldAtPointer = nextCamera.ScreenToWorld(input.MousePosition, viewport);
			nextCamera = nextCamera with { Position = nextCamera.Position + (anchorWorld - nextWorldAtPointer) };
		}

		_client.WorldCamera.Set(ClampCamera(nextCamera, viewport));
	}

	private bool HandleCameraPan(IInputState input, bool hudHandled)
	{
		if (!_isPanningCamera)
		{
			if (hudHandled || !input.WasMouseButtonPressed(MouseButton.Right))
				return false;

			_isPanningCamera = true;
			_rightPanDragged = false;
			_rightPanStartScreen = input.MousePosition;
			_lastPanScreenPosition = input.MousePosition;
			return true;
		}

		if (!_rightPanDragged &&
		    Vector2.DistanceSquared(input.MousePosition, _rightPanStartScreen) >=
		    RightClickDragThreshold * RightClickDragThreshold)
		{
			_rightPanDragged = true;
		}

		var camera = _client.WorldCamera.Current;
		var viewport = GetViewportSize();
		if (viewport is { X: > 0f, Y: > 0f } && input.MousePosition != _lastPanScreenPosition)
		{
			var previousWorld = camera.ScreenToWorld(_lastPanScreenPosition, viewport);
			var currentWorld = camera.ScreenToWorld(input.MousePosition, viewport);
			var nextCamera = camera with { Position = camera.Position + (previousWorld - currentWorld) };
			_client.WorldCamera.Set(ClampCamera(nextCamera, viewport));
		}

		_lastPanScreenPosition = input.MousePosition;
		if (input.WasMouseButtonReleased(MouseButton.Right) || !input.IsMouseButtonDown(MouseButton.Right))
		{
			var wasDrag = _rightPanDragged;
			_isPanningCamera = false;
			_rightPanDragged = false;

			if (!wasDrag && !hudHandled)
				IssueRightClickOrder(input);
		}

		return true;
	}

	private void IssueRightClickOrder(IInputState input)
	{
		if (_loop.World is not { } world || _matchView.LocalPlayerId is not { } localPlayerId)
			return;

		PruneSelectedUnits();
		if (_selectedUnits.Count == 0) return;

		var owned = new List<UnitId>(_selectedUnits.Count);
		for (var i = 0; i < _selectedUnits.Count; i++)
		{
			var unitId = _selectedUnits[i];
			if (!world.Units.TryResolve(world.World, unitId, out var entity)) continue;
			if (entity.TryGet<OwnerComponent>(out var owner) && owner.PlayerId == localPlayerId)
				owned.Add(unitId);
		}

		if (owned.Count == 0) return;

		var group = new UnitGroup(owned.ToArray());
		var worldPos = ScreenToWorld(input.MousePosition);
		var fog = world.TryGetService<FogOfWarService>(out var foundFog) && foundFog.Enabled
			? foundFog
			: null;

		if (TryPickVisibleHostileUnit(world, fog, localPlayerId, worldPos, out var targetUnit))
		{
			_loop.Input.Add(new WaypointCommand(
				group,
				WaypointType.Attack,
				WaypointAddType.Replace,
				new UnitTarget(targetUnit))
			{
				WorldKey = world.Key,
				PlayerId = localPlayerId,
			});
			return;
		}

		_loop.Input.Add(new WaypointCommand(
			group,
			WaypointType.Move,
			WaypointAddType.Replace,
			new GroundTarget(new Vector2d((Fixed64)worldPos.X, (Fixed64)worldPos.Y)))
		{
			WorldKey = world.Key,
			PlayerId = localPlayerId,
		});
	}

	private bool TryPickVisibleHostileUnit(
		GameWorld world,
		FogOfWarService? fog,
		int localPlayerId,
		Vector2 worldPoint,
		out UnitId targetUnit)
	{
		var camera = _client.WorldCamera.Current;
		var minClickRadius = DefaultClickSelectRadius / MathF.Max(Camera2D.MinZoom, camera.Zoom);
		var bestDistSq = float.MaxValue;
		var found = false;
		var bestUnit = default(UnitId);

		world.World.Query(in _selectableUnitQuery,
			(Entity entity, ref TransformComponent transform, ref HealthComponent health, ref OwnerComponent owner) =>
			{
				if (health.Health <= 0) return;
				if (!world.Players.AreHostile(localPlayerId, owner.PlayerId)) return;
				if (fog is not null && !fog.IsUnitVisibleTo(world, localPlayerId, entity)) return;
				if (!world.Units.TryGet(entity, out var unitId)) return;

				var radius = entity.TryGet<CollisionComponent>(out var collision) && collision.Radius > 0
					? collision.Radius
					: 0f;
				var maxRadius = MathF.Max(radius, minClickRadius);
				var dx = (float)transform.Position.X - worldPoint.X;
				var dy = (float)transform.Position.Y - worldPoint.Y;
				var distSq = dx * dx + dy * dy;

				if (distSq > maxRadius * maxRadius) return;
				if (found && (distSq > bestDistSq ||
				              (MathF.Abs(distSq - bestDistSq) <= float.Epsilon && unitId.Value >= bestUnit.Value)))
					return;

				found = true;
				bestDistSq = distSq;
				bestUnit = unitId;
			});

		targetUnit = bestUnit;
		return found;
	}

	private bool HandleBoxSelection(IInputState input, bool hudHandled)
	{
		if (!_isBoxSelecting)
		{
			if (hudHandled || !input.WasMouseButtonPressed(MouseButton.Left))
				return false;

			_isBoxSelecting = true;
			_selectionStartScreen = input.MousePosition;
			_selectionCurrentScreen = input.MousePosition;
			_selectionStartWorld = ScreenToWorld(input.MousePosition);
			_selectionCurrentWorld = _selectionStartWorld;
			return true;
		}

		_selectionCurrentScreen = input.MousePosition;
		_selectionCurrentWorld = ScreenToWorld(input.MousePosition);

		if (input.WasMouseButtonReleased(MouseButton.Left) || !input.IsMouseButtonDown(MouseButton.Left))
		{
			var isBoxDrag = IsBoxDrag();
			var additive = input.IsKeyDown(Key.LShift) || input.IsKeyDown(Key.RShift);
			_isBoxSelecting = false;
			CommitSelection(isBoxDrag, additive);
		}

		return true;
	}

	private void CommitSelection(bool isBoxDrag, bool additive)
	{
		if (_loop.World is not { } world)
		{
			if (!additive) _selectedUnits.Clear();
			return;
		}

		PruneSelectedUnits();
		if (!additive) _selectedUnits.Clear();

		var localPlayerId = _matchView.LocalPlayerId;

		if (isBoxDrag)
		{
			var box = NormalizeRect(_selectionStartWorld, _selectionCurrentWorld);
			world.World.Query(in _selectableUnitQuery,
				(Entity entity, ref TransformComponent transform, ref HealthComponent health, ref OwnerComponent owner) =>
				{
					if (health.Health <= 0) return;
					if (localPlayerId is { } playerId && owner.PlayerId != playerId) return;
					if (!world.Units.TryGet(entity, out var unitId)) return;

					var radius = entity.TryGet<CollisionComponent>(out var collision) && collision.Radius > 0
						? collision.Radius
						: 0f;
					var x = (float)transform.Position.X;
					var y = (float)transform.Position.Y;

					if (x + radius < box.Left || x - radius > box.Right ||
					    y + radius < box.Top || y - radius > box.Bottom)
						return;

					_selectedUnits.Add(unitId);
				});
		}
		else
		{
			var point = _selectionCurrentWorld;
			var camera = _client.WorldCamera.Current;
			var minClickRadius = DefaultClickSelectRadius / MathF.Max(Camera2D.MinZoom, camera.Zoom);
			var bestDistSq = float.MaxValue;
			var found = false;
			UnitId bestUnit = default;

			world.World.Query(in _selectableUnitQuery,
				(Entity entity, ref TransformComponent transform, ref HealthComponent health, ref OwnerComponent owner) =>
				{
					if (health.Health <= 0) return;
					if (localPlayerId is { } playerId && owner.PlayerId != playerId) return;
					if (!world.Units.TryGet(entity, out var unitId)) return;

					var radius = entity.TryGet<CollisionComponent>(out var collision) && collision.Radius > 0
						? collision.Radius
						: 0f;
					var maxRadius = MathF.Max(radius, minClickRadius);
					var dx = (float)transform.Position.X - point.X;
					var dy = (float)transform.Position.Y - point.Y;
					var distSq = dx * dx + dy * dy;

					if (distSq > maxRadius * maxRadius) return;
					if (found && (distSq > bestDistSq || (MathF.Abs(distSq - bestDistSq) <= float.Epsilon && unitId.Value >= bestUnit.Value)))
						return;

					found = true;
					bestDistSq = distSq;
					bestUnit = unitId;
				});

			if (found) _selectedUnits.Add(bestUnit);
		}

		if (_selectedUnits.Count > 1)
		{
			_selectedUnits.Sort(static (left, right) => left.Value.CompareTo(right.Value));
			var write = 1;
			for (var read = 1; read < _selectedUnits.Count; read++)
			{
				if (_selectedUnits[read] == _selectedUnits[write - 1]) continue;
				_selectedUnits[write++] = _selectedUnits[read];
			}

			if (write < _selectedUnits.Count)
				_selectedUnits.RemoveRange(write, _selectedUnits.Count - write);
		}
	}

	private void PruneSelectedUnits()
	{
		if (_selectedUnits.Count == 0 || _loop.World is not { } world) return;

		for (var i = _selectedUnits.Count - 1; i >= 0; i--)
		{
			if (!world.Units.TryResolve(world.World, _selectedUnits[i], out var entity) ||
			    !entity.TryGet<HealthComponent>(out var health) ||
			    health.Health <= 0)
			{
				_selectedUnits.RemoveAt(i);
			}
		}
	}

	private bool IsBoxDrag()
		=> Vector2.DistanceSquared(_selectionStartScreen, _selectionCurrentScreen) >=
		   BoxSelectDragThreshold * BoxSelectDragThreshold;

	private Vector2 GetViewportSize()
	{
		var size = _client.Window.Size;
		return new Vector2(size.Width, size.Height);
	}

	private Vector2 ScreenToWorld(Vector2 screen)
	{
		var viewport = GetViewportSize();
		var camera = _client.WorldCamera.Current;
		return viewport is { X: > 0f, Y: > 0f }
			? camera.ScreenToWorld(screen, viewport)
			: camera.Position;
	}

	private Camera2D ClampCamera(Camera2D camera, Vector2 viewport)
	{
		if (_session.GameMap is not { } map) return camera;

		var bounds = map.Bounds;
		if (viewport is not { X: > 0f, Y: > 0f })
		{
			return camera with
			{
				Position = new Vector2(
					Math.Clamp(camera.Position.X, bounds.Left, bounds.Right),
					Math.Clamp(camera.Position.Y, bounds.Top, bounds.Bottom)),
			};
		}

		var minZoom = ComputeMinZoom(viewport);
		var maxZoom = MathF.Max(minZoom, MaxZoom);
		var clampedZoom = Math.Clamp(camera.Zoom, minZoom, maxZoom);
		var clamped = clampedZoom == camera.Zoom ? camera : camera with { Zoom = clampedZoom };
		return clamped.ClampTo(bounds, viewport);
	}

	private static RectangleF NormalizeRect(Vector2 start, Vector2 end)
	{
		var left = MathF.Min(start.X, end.X);
		var top = MathF.Min(start.Y, end.Y);
		return new RectangleF(left, top, MathF.Abs(end.X - start.X), MathF.Abs(end.Y - start.Y));
	}
}
