using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Arch.Core;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using SFML.System;
using Zio;

namespace EdgeOfPlain.Client.Scenes.Tests;

public sealed class TestMapScene : Scene
{
	public const string MapPath = "/assets/base/Map/testMap.json";

	private const int UiLayer = 1000;
	private const float DeleteRadius = 24f;
	private const int MaxUnitsPerOrder = 512;

	private static readonly Fixed64 _stepDuration = GameLoop.DefaultFixedStep;

	private readonly ClientContext _client;
	private readonly MatchSession _session;
	private readonly MatchLoop _loop;
	private readonly WorldDebugRenderer _debugRenderer;
	private readonly ProjectileRenderer _projectileRenderer = new();

	private MapRenderPipeline? _pipeline;
	private float _mapRenderTime;
	private SpriteBatch? _uiSprites;
	private SpriteBatch? _unitSprites;
	private UiRoot? _ui;
	private EntityDef? _unitDef;
	private UPath? _unitTexture;
	private SceneContext? _context;
	private EventSubscription _resizeSubscription;
	private SimulationRenderClock _renderClock = new(_stepDuration);
	private Vector2 _viewport;

	public TestMapScene(ClientContext client, MatchSession session)
	{
		_client = client ?? throw new ArgumentNullException(nameof(client));
		_session = session ?? throw new ArgumentNullException(nameof(session));
		_loop = new MatchLoop(_session);
		_debugRenderer = new WorldDebugRenderer(_client.RenderTarget);
	}

	public GameMap? GameMap { get; private set; }

	public Task SynchronizeAsync(CancellationToken cancellationToken = default)
		=> (_session.Server ?? throw new InvalidOperationException("The scene has no room."))
			.SynchronizeAsync(cancellationToken);

	public override void Enter(SceneContext context)
	{
		_context = context;
		_unitDef = FindUnitDefinition();
		_unitTexture = _unitDef?.ResolveResourcePath(_unitDef.Texture);
		_session.Client.Synchronized += OnSynchronized;

		EnsureWorldResources();
		if (_loop.World is not null && _session.GameMap is { } initialMap)
			_client.WorldCamera.Reset(new Camera2D(new Vector2(initialMap.Bounds.Width / 2f, initialMap.Bounds.Height / 2f)));

		_uiSprites = new SpriteBatch(_client.Ui, _client.Assets, _client.Fonts);
		_unitSprites = new SpriteBatch(_client.RenderTarget, _client.Assets, _client.Fonts);
		_ui = new UiRoot();

		CreateZoomButton("+", new Vector2(-16f, -16f), 1.25f);
		CreateZoomButton("-", new Vector2(-76f, -16f), 0.8f);

		var size = _client.Window.Size;
		ResizeUi(new Vector2(size.Width, size.Height));

		_resizeSubscription =
			_client.Events.Subscribe<WindowResizedEvent>(e => ResizeUi(new Vector2(e.Current.Width, e.Current.Height)));
	}

	public override bool HandleInput(IInputState input)
	{
		if (_ui is not null)
		{
			var pointer = _client.Ui.WindowToUi(input.MousePosition);
			_ui.UpdatePointer(new PointerInput(
				pointer,
				input.IsMouseButtonDown(MouseButton.Left),
				input.WasMouseButtonPressed(MouseButton.Left),
				input.WasMouseButtonReleased(MouseButton.Left)));
		}

		var world = _loop.World;
		if (world is null) return false;

		if (input.WasKeyPressed(Key.Num1) || input.WasKeyPressed(Key.Numpad1))
			QueueSpawn(world, input, ownerPlayerId: _session.Client.PlayerId ?? 0, team: 0);
		if (input.WasKeyPressed(Key.Num2) || input.WasKeyPressed(Key.Numpad2))
			QueueSpawn(world, input, ownerPlayerId: _session.Client.PlayerId == 1 ? 2 : 1, team: 1);
		if (input.WasMouseButtonPressed(MouseButton.Right)) QueueDelete(world, input);

		return true;
	}

	public override void Update(LogicTime time, IInputState input)
	{
		PumpMatch(time.Delta);
	}

	public override void Draw(RenderTime time)
	{
		PumpMatch(_stepDuration);
		var alpha = _renderClock.Advance(time.FrameDelta);

		var camera = _client.WorldCamera.Evaluate((float)time.Alpha);
		_client.Window.Camera = camera;

		if (_pipeline is not null)
		{
			_mapRenderTime += (float)time.FrameDelta;
			_pipeline.Begin(camera, _mapRenderTime);
			_pipeline.End();
		}

		if (_loop.World is { } world && _unitSprites is not null)
		{
			_debugRenderer.DrawUnits(_unitSprites, world, _unitTexture, camera, alpha, _stepDuration);
			_projectileRenderer.Draw(_unitSprites, world, camera, alpha);
		}

		if (_ui is null || _uiSprites is null) return;

		var windowSize = _client.Window.Size;
		if (_client.Ui.Sync(new Vector2u((uint)windowSize.Width, (uint)windowSize.Height)))
			ResizeUi(new Vector2(windowSize.Width, windowSize.Height));

		_client.Ui.ClearTransparent();
		_uiSprites.Begin();
		_ui.Draw(_uiSprites);
		_uiSprites.End();
		_client.Ui.Compose(_client.ScreenTarget);
	}

	public override void Exit()
	{
		_resizeSubscription.Dispose();

		_uiSprites?.Dispose();
		_uiSprites = null;
		_ui = null;

		_unitSprites?.Dispose();
		_unitSprites = null;
		_debugRenderer.Reset();
		_projectileRenderer.Reset();

		_loop.Dispose();

		_session.Client.Synchronized -= OnSynchronized;
		_session.Dispose();

		_pipeline?.Dispose();
		_pipeline = null;
		_renderClock.Reset();
		_context = null;
	}

	private bool PumpMatch(Fixed64 delta)
	{
		_loop.Poll();

		if (_loop.IsDisconnected)
		{
			var reason = _loop.DisconnectReason ?? "连接已断开";
			_context?.Scenes.Replace(new TestMultiplayerScene(_client, $"对局连接已断开：{reason}"));
			return false;
		}

		EnsureWorldResources();

		if (!_loop.IsRunning) return false;
		var advanced = _loop.Step(delta);
		if (advanced <= 0) return false;

		_renderClock.RecordSteps(advanced);
		return true;
	}

	private void EnsureWorldResources()
	{
		if (_loop.World is not { } world) return;

		GameMap = world.Map;

		if (_pipeline is null && _session.GameMap is { } map)
		{
			_pipeline = new MapRenderPipeline(map, _client);
			_client.WorldCamera.Reset(new Camera2D(new Vector2(map.Bounds.Width / 2f, map.Bounds.Height / 2f)));
		}
	}

	private EntityDef? FindUnitDefinition()
	{
		var defs = _client.RequiredSession.Content.Store.All<EntityDef>().ToArray();
		return defs.FirstOrDefault(def => def.Id == "nns-baseInfantry")
		       ?? defs.FirstOrDefault(def => def.Traits.Exists(trait => trait is MovementTrait));
	}

	private void QueueSpawn(GameWorld world, IInputState input, int ownerPlayerId, int team)
	{
		if (_unitDef is null) return;

		var position = ToWorld(input.MousePosition);
		var rotation = (Fixed64)(Random.Shared.NextSingle() * MathF.Tau);
		var transform = new TransformComponent
		{
			Position = position,
			PreviousPosition = position,
			Rotation = rotation,
			PreviousRotation = rotation,
		};

		_loop.Input.Add(new SpawnEntityCommand(_unitDef, transform)
		{
			WorldKey = world.Key,
			OwnerPlayerId = ownerPlayerId,
			Team = team,
		});
	}

	private void QueueDelete(GameWorld world, IInputState input)
	{
		var point = ToWorld(input.MousePosition);
		var description = new QueryDescription().WithAll<TransformComponent, HealthComponent>();

		UnitId target = default;
		var found = false;
		var best = (Fixed64)(DeleteRadius * DeleteRadius);

		world.World.Query(description, (Entity entity, ref TransformComponent transform) =>
		{
			var distance = (transform.Position - point).MagnitudeSquared;
			if (distance > best || !world.Units.TryGet(entity, out var id)) return;

			best = distance;
			target = id;
			found = true;
		});

		if (found)
		{
			_loop.Input.Add(new DeleteEntityCommand(target) { WorldKey = world.Key });
			return;
		}

		var handles = new EntityHandle[MaxUnitsPerOrder];
		var count = world.CollectEntities(description, handles);

		var selected = Math.Min(count, handles.Length);
		if (selected == 0) return;
		_loop.Input.Add(new WaypointCommand(world.Select([.. handles.AsSpan(0, selected)]),
			WaypointType.Move, WaypointAddType.Replace, new GroundTarget(point)) { WorldKey = world.Key, });
	}

	private void OnSynchronized()
	{
		_pipeline?.Dispose();
		_pipeline = null;
		_renderClock.Reset();
		EnsureWorldResources();
	}

	private Vector2d ToWorld(Vector2 screen)
	{
		var size = _client.Window.Size;
		var world = _client.WorldCamera.Current.ScreenToWorld(screen, new Vector2(size.Width, size.Height));
		return new Vector2d((Fixed64)world.X, (Fixed64)world.Y);
	}

	private void CreateZoomButton(string text, Vector2 offset, float factor)
	{
		var button = new ColoredButton
		{
			Name = $"Zoom{text}",
			Text =
			{
				Text = text,
				TextSize = 24,
			},
			Layer = UiLayer,
		};

		button.SetAnchored(new Vector2(1f, 1f), offset, new Vector2(52f, 52f), new Vector2(1f, 1f));
		button.Clicked += _ => Zoom(factor);

		_ui?.Add(button);
	}

	private void Zoom(float factor)
	{
		var camera = _client.WorldCamera.Current;

		_client.WorldCamera.Set(camera with { Zoom = Math.Clamp(camera.Zoom * factor, 0.25f, 4f) });
	}

	private void ResizeUi(Vector2 viewport)
	{
		if (viewport.X <= 0f || viewport.Y <= 0f) return;

		_client.Ui.Sync(new Vector2u((uint)viewport.X, (uint)viewport.Y));
		_viewport = _client.Ui.SizeF;
		_ui?.Resize(_viewport);
	}
}
