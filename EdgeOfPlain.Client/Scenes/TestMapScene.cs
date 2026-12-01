using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Content.Behaviors;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Waypoint;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;
using SFML.Graphics;
using SFML.System;
using Zio;
using SfColor = SFML.Graphics.Color;

namespace EdgeOfPlain.Client.Scenes
{
	public sealed class TestMapScene : Scene
	{
		public const string MapPath = "/assets/base/Map/testMap.toml";

		private const int UiLayer = 1000;
		private const int UnitLayer = 10;

		private const float UnitVisualSize = 40f;
		private const float DeleteRadius = 24f;
		private const int MaxUnitsPerOrder = 512;

		private static readonly Vector2 _unitOrigin = new(UnitVisualSize / 2f, UnitVisualSize / 2f);
		private static readonly Vector2[] _radiusCircle = CreateRadiusCircle();
		private static readonly SfColor _collisionColor = new(80, 230, 120, 220);
		private static readonly SfColor _disabledCollisionColor = new(150, 150, 150, 170);
		private static readonly SfColor _pathColor = new(80, 205, 255, 220);
		private static readonly SfColor _goalColor = new(255, 210, 70, 255);
		private static readonly Fixed64 _stepDuration = GameLoop.DefaultFixedStep;

		private readonly MatchSession _session;
		private readonly MatchLoop _loop;

		private MapRenderPipeline? _pipeline;
		private SpriteBatch? _uiSprites;
		private SpriteBatch? _unitSprites;
		private UiRoot? _ui;
		private UnitDef? _unitDef;
		private UPath? _unitTexture;
		private SceneContext? _context;
		private EventSubscription _resizeSubscription;
		private Fixed64 _stepTimer;
		private Vector2 _viewport;

		private Vertex[] _debugVertices = new Vertex[1024];
		private int _debugVertexCount;

		public TestMapScene(MatchSession session)
		{
			_session = session ?? throw new ArgumentNullException(nameof(session));
			_loop = new MatchLoop(_session);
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
				GameContext.WorldCamera.Reset(new Camera2D(new Vector2(initialMap.Bounds.Width / 2f, initialMap.Bounds.Height / 2f)));

			_uiSprites = new SpriteBatch(GameContext.Ui);
			_unitSprites = new SpriteBatch(GameContext.RenderTarget);
			_ui = new UiRoot();

			CreateZoomButton("+", new Vector2(-16f, -16f), 1.25f);
			CreateZoomButton("-", new Vector2(-76f, -16f), 0.8f);

			var size = GameContext.Window.Size;
			ResizeUi(new Vector2(size.Width, size.Height));

			_resizeSubscription =
				EventBus.Subscribe<WindowResizedEvent>(e => ResizeUi(new Vector2(e.Current.Width, e.Current.Height)));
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

			var world = _loop.World;
			if (world is null) return false;

			var overUi = _ui?.PointerOverUi ?? false;

			if (!overUi && input.WasMouseButtonPressed(MouseButton.Left)) QueueSpawn(world, input);
			if (input.WasMouseButtonPressed(MouseButton.Right)) QueueDelete(world, input);

			return true;
		}

		public override void Update(LogicTime time, IInputState input)
		{
			_loop.Poll();

			if (_loop.IsDisconnected)
			{
				var reason = _loop.DisconnectReason ?? "连接已断开";
				_context?.Scenes.Replace(new TestMultiplayerScene($"对局连接已断开：{reason}"));
				return;
			}

			EnsureWorldResources();

			if (!_loop.IsRunning) return;
			if (_loop.Step(time) > 0) _stepTimer = Fixed64.Zero;
		}

		public override void Draw(RenderTime time)
		{
			_loop.Poll();

			_stepTimer += time.FrameDelta;
			var alpha = FixedMath.Clamp(_stepTimer / _stepDuration, Fixed64.Zero, Fixed64.One);

			var camera = GameContext.WorldCamera.Evaluate((float)time.Alpha);
			GameContext.Window.Camera = camera;

			if (_pipeline is not null)
			{
				_pipeline.Begin(camera);
				_pipeline.End();
			}

			if (_loop.World is { } world) DrawUnits(world, camera, alpha);

			if (_ui is null || _uiSprites is null) return;

			var windowSize = GameContext.Window.Size;
			if (GameContext.Ui.Sync(new Vector2u((uint)windowSize.Width, (uint)windowSize.Height)))
				ResizeUi(new Vector2(windowSize.Width, windowSize.Height));

			GameContext.Ui.ClearTransparent();
			_uiSprites.Begin();
			_ui.Draw(_uiSprites);
			_uiSprites.End();
			GameContext.Ui.Compose(GameContext.ScreenTarget);
		}

		public override void Exit()
		{
			_resizeSubscription.Dispose();

			_uiSprites?.Dispose();
			_uiSprites = null;
			_ui = null;

			_unitSprites?.Dispose();
			_unitSprites = null;
			_debugVertices = [];
			_debugVertexCount = 0;

			_loop.Dispose();

			_session.Client.Synchronized -= OnSynchronized;
			_session.Dispose();

			_pipeline?.Dispose();
			_pipeline = null;
			_context = null;
		}

		private void EnsureWorldResources()
		{
			if (_loop.World is not { } world) return;

			GameMap = world.Map;

			if (_pipeline is null && _session.GameMap is { } map)
			{
				_pipeline = new MapRenderPipeline(map);
				GameContext.WorldCamera.Reset(new Camera2D(new Vector2(map.Bounds.Width / 2f, map.Bounds.Height / 2f)));
			}
		}

		private static UnitDef? FindUnitDefinition()
		{
			foreach (var def in ContentStore.All<UnitDef>()) return def;
			return null;
		}

		private void QueueSpawn(GameWorld world, IInputState input)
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

			_loop.Input.Add(new SpawnEntityCommand(_unitDef, transform, 0) { WorldKey = world.Key });
		}

		private void QueueDelete(GameWorld world, IInputState input)
		{
			var point = ToWorld(input.MousePosition);
			var description = new QueryDescription().WithAll<TransformComponent>();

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
			_stepTimer = Fixed64.Zero;
			EnsureWorldResources();
		}

		private void DrawUnits(GameWorld world, Camera2D camera, Fixed64 alpha)
		{
			if (_unitSprites is null) return;

			var description = new QueryDescription().WithAll<TransformComponent>();
			var sprites = _unitSprites;

			sprites.Begin(camera);

			if (_unitTexture is not null)
			{
				world.World.Query(description, (ref TransformComponent transform) =>
				{
					var position = Vector2d.Lerp(transform.PreviousPosition, transform.Position, alpha);
					var rotation = AngleExtension.LerpAngle(transform.PreviousRotation, transform.Rotation, alpha);
					sprites.Draw(
						new RenderMetadata
						{
							Texture = _unitTexture,
							Layer = UnitLayer,
							Size = new Vector2(UnitVisualSize),
							Origin = _unitOrigin,
							Rotation = (float)rotation,
						},
						(float)position.X,
						(float)position.Y);
				});
			}

			sprites.End();
			DrawUnitDebug(world, camera, alpha);
		}

		private void DrawUnitDebug(GameWorld world, Camera2D camera, Fixed64 alpha)
		{
			_debugVertexCount = 0;
			var size = GameContext.RenderTarget.Size;
			var bounds = camera.CullingBounds(new Vector2(size.X, size.Y));
			var description = new QueryDescription().WithAll<TransformComponent, CollisionComponent>();

			world.World.Query(description, (ref TransformComponent transform, ref CollisionComponent collision) =>
			{
				if (collision.Radius <= 0) return;
				var interpolated = Vector2d.Lerp(transform.PreviousPosition, transform.Position, alpha);
				var center = new Vector2((float)interpolated.X, (float)interpolated.Y);
				var radius = (float)collision.Radius;
				if (center.X + radius < bounds.Left || center.X - radius > bounds.Right ||
				    center.Y + radius < bounds.Top || center.Y - radius > bounds.Bottom) return;
				var color = collision.EnableCollision ? _collisionColor : _disabledCollisionColor;
				for (var i = 0; i < _radiusCircle.Length; i++)
					AppendDebugLine(center + _radiusCircle[i] * radius,
						center + _radiusCircle[(i + 1) % _radiusCircle.Length] * radius, color);
			});

			foreach (var (handle, path) in world.Pathfinding.Paths)
			{
				var entity = handle.Value;
				if (!entity.IsAlive() || !entity.TryGet<TransformComponent>(out var transform) ||
				    path.Index < 0 || path.Index >= path.Waypoints.Count) continue;
				var interpolated = Vector2d.Lerp(transform.PreviousPosition, transform.Position, alpha);
				var previous = new Vector2((float)interpolated.X, (float)interpolated.Y);
				for (var i = path.Index; i < path.Waypoints.Count; i++)
				{
					var waypoint = path.Waypoints[i];
					var next = new Vector2((float)waypoint.X, (float)waypoint.Y);
					AppendDebugLine(previous, next, _pathColor);
					var last = i == path.Waypoints.Count - 1;
					AppendDebugMarker(next, (last ? 5f : 3f) / camera.Zoom, last ? _goalColor : _pathColor);
					previous = next;
				}
			}

			if (_debugVertexCount > 0)
				GameContext.RenderTarget.Draw(_debugVertices, 0, (uint)_debugVertexCount, PrimitiveType.Lines, RenderStates.Default);
		}

		private void AppendDebugLine(Vector2 from, Vector2 to, SfColor color)
		{
			if (_debugVertexCount + 2 > _debugVertices.Length)
				Array.Resize(ref _debugVertices, Math.Max(256, _debugVertices.Length * 2));

			_debugVertices[_debugVertexCount++] = new Vertex(new Vector2f(from.X, from.Y), color);
			_debugVertices[_debugVertexCount++] = new Vertex(new Vector2f(to.X, to.Y), color);
		}

		private void AppendDebugMarker(Vector2 position, float size, SfColor color)
		{
			AppendDebugLine(position - new Vector2(size, 0), position + new Vector2(size, 0), color);
			AppendDebugLine(position - new Vector2(0, size), position + new Vector2(0, size), color);
		}

		private static Vector2[] CreateRadiusCircle()
		{
			var points = new Vector2[64];
			for (var i = 0; i < points.Length; i++)
			{
				var angle = MathF.Tau * i / points.Length;
				points[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
			}

			return points;
		}

		private Vector2d ToWorld(Vector2 screen)
		{
			var size = GameContext.Window.Size;
			var world = GameContext.WorldCamera.Current.ScreenToWorld(screen, new Vector2(size.Width, size.Height));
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
			var camera = GameContext.WorldCamera.Current;

			GameContext.WorldCamera.Set(camera with { Zoom = Math.Clamp(camera.Zoom * factor, 0.25f, 4f) });
		}

		private void ResizeUi(Vector2 viewport)
		{
			if (viewport.X <= 0f || viewport.Y <= 0f) return;

			GameContext.Ui.Sync(new Vector2u((uint)viewport.X, (uint)viewport.Y));
			_viewport = GameContext.Ui.SizeF;
			_ui?.Resize(_viewport);
		}
	}
}
