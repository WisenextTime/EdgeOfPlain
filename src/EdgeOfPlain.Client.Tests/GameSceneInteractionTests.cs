using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using System.Reflection;
using System.Threading;
using Arch.Core.Extensions;
using EdgeOfPlain.Client.Api.Input;
using EdgeOfPlain.Client.Api.Mods;
using EdgeOfPlain.Client.Mods;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Scenes;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Content.Base.UI;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using EdgeOfPlain.Net;
using FixedMathSharp;
using SFML.Graphics;
using SFML.System;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class GameSceneInteractionTests : IDisposable
{
	private readonly UiFonts _fonts = new();
	private readonly FakeRenderTarget _target = new() { Size = new Vector2u(1280, 720) };
	private readonly FakeUiSurface _ui = new(new Vector2u(1280, 720));
	private readonly FakeGameWindow _window = new();
	private readonly ClientContext _client;

	public GameSceneInteractionTests()
	{
		_client = new ClientContext(_window, _fonts, _target, _ui);
	}

	public void Dispose()
	{
		_client.Dispose();
		_fonts.Dispose();
	}

	private record struct CustomOrderCommand(int Tag) : INetworkCommand
	{
		public void Serialize(CommandWriter writer) => writer.WriteInt32(Tag);
		public void Deserialize(CommandReader reader) => this = new CustomOrderCommand(reader.ReadInt32());
	}

	private sealed class CustomOrderApplier : ICommandApplier<CustomOrderCommand>
	{
		public void Apply(GameWorld world, in CustomOrderCommand command) { }
	}

	private sealed class CustomOrderMod : Mod
	{
		public override ModInfo ModInfo { get; } = new("custom", new Version(1, 0, 0));
		public override void InitMod(ModContext context) => context.AddApplier(new CustomOrderApplier());
	}

	private sealed class CustomOrderClientMod : ClientMod
	{
		public override ModInfo ModInfo { get; } = new("custom", new Version(1, 0, 0));

		public override void InitClient(ClientModContext context)
		{
			context.RegisterActionCommand("order", static ctx => new CustomOrderCommand(ctx.SelectedUnits.Count), Key.C);
		}
	}

	private (EngineSession Session, ClientModSession ClientMods, MatchSession Match, GameScene Scene, MatchLoop Loop, int LocalPlayerId)
		StartGameScene(int mapWidth = 64, int mapHeight = 64, Map? customMap = null, MatchRules? rules = null)
	{
		var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod(), new CustomOrderMod()],
			LoadModPackages = false,
		});

		var clientMods = ClientModHost.Load(_client, session, [new BaseClientMod(), new CustomOrderClientMod()]);
		_client.AttachSession(session, clientMods);

		var match = MatchSession.Host(session.Content, "Tester", port: 0, local: true);
		Assert.True(SpinWait.SpinUntil(() =>
		{
			match.Poll();
			return match.Client.PlayerId is not null && match.Client.Room.Players.Count == 1;
		}, TimeSpan.FromSeconds(5)));

		match.StartMatch(customMap ?? new Map(mapWidth, mapHeight), rules: rules);

		var scene = new GameScene(_client, match);
		var manager = new SceneManager();
		scene.Enter(new SceneContext(_window, manager));

		Assert.True(SpinWait.SpinUntil(() =>
		{
			scene.Update(new LogicTime(0, GameLoop.DefaultFixedStep, Fixed64.Zero), new InputState());
			return match is { IsStarted: true, Core: not null, GameMap: not null };
		}, TimeSpan.FromSeconds(5)));

		var loopField = typeof(GameScene).GetField("_loop", BindingFlags.NonPublic | BindingFlags.Instance)!;
		var loop = (MatchLoop)loopField.GetValue(scene)!;

		Assert.True(SpinWait.SpinUntil(() =>
		{
			loop.Poll();
			return loop.World is not null;
		}, TimeSpan.FromSeconds(5)));

		return (session, clientMods, match, scene, loop, match.Client.PlayerId!.Value);
	}

	private static UnitId SpawnUnit(GameWorld world, EntityDef def, float x, float y, int ownerPlayerId)
	{
		var pos = new Vector2d((Fixed64)x, (Fixed64)y);
		var entity = world.SpawnEntity(def, new TransformComponent
		{
			Position = pos,
			PreviousPosition = pos,
		}, ownerPlayerId);
		Assert.True(world.Units.TryGet(entity, out var id));
		return id;
	}

	private static List<ICommand> GetQueuedCommands(NetworkCommandInput input)
	{
		var field = typeof(NetworkCommandInput).GetField("_commandsBuffer", BindingFlags.NonPublic | BindingFlags.Instance)!;
		return (List<ICommand>)field.GetValue(input)!;
	}

	[Fact]
	public void MouseWheelZoomsClampsAndAnchorsWorldPointUnderCursor()
	{
		var (_, clientMods, match, scene, _, _) = StartGameScene();
		try
		{
			var mapBounds = match.GameMap!.Bounds;
			var viewport = new Vector2(_window.Size.Width, _window.Size.Height);
			var expectedMinZoom = MathF.Min(viewport.X / mapBounds.Width, viewport.Y / mapBounds.Height);
			Assert.Equal(expectedMinZoom, scene.MinZoom, 4);

			var cursor = new Vector2(300f, 200f);
			var initialCamera = _client.WorldCamera.Current;
			var worldBefore = initialCamera.ScreenToWorld(cursor, viewport);

			var zoomIn = new InputState();
			zoomIn.BeginFrame();
			zoomIn.OnMouseMoved(cursor.X, cursor.Y);
			zoomIn.OnScroll(2f);
			Assert.True(scene.HandleInput(zoomIn));

			var afterZoomIn = _client.WorldCamera.Current;
			Assert.True(afterZoomIn.Zoom > initialCamera.Zoom);

			var worldAfter = afterZoomIn.ScreenToWorld(cursor, viewport);
			Assert.Equal(worldBefore.X, worldAfter.X, 1);
			Assert.Equal(worldBefore.Y, worldAfter.Y, 1);

			// Clamp to MaxZoom
			var clampMax = new InputState();
			clampMax.BeginFrame();
			clampMax.OnMouseMoved(cursor.X, cursor.Y);
			clampMax.OnScroll(100f);
			scene.HandleInput(clampMax);
			Assert.Equal(scene.MaxZoom, _client.WorldCamera.Current.Zoom, 4);

			// Clamp to MinZoom (fits full map in viewport and centers camera)
			var clampMin = new InputState();
			clampMin.BeginFrame();
			clampMin.OnMouseMoved(cursor.X, cursor.Y);
			clampMin.OnScroll(-100f);
			scene.HandleInput(clampMin);
			var minCamera = _client.WorldCamera.Current;
			Assert.Equal(expectedMinZoom, minCamera.Zoom, 4);
			Assert.Equal(mapBounds.Width / 2f, minCamera.Position.X, 2);
			Assert.Equal(mapBounds.Height / 2f, minCamera.Position.Y, 2);

			var minWorldBounds = minCamera.WorldBounds(viewport);
			Assert.True(minWorldBounds.Left <= mapBounds.Left + 0.01f);
			Assert.True(minWorldBounds.Right >= mapBounds.Right - 0.01f);
			Assert.True(minWorldBounds.Top <= mapBounds.Top + 0.01f);
			Assert.True(minWorldBounds.Bottom >= mapBounds.Bottom - 0.01f);
		}
		finally
		{
			scene.Exit();
			clientMods.Dispose();
		}
	}

	[Fact]
	public void RightButtonDragPansCameraScaledByZoomClampedToMapAndStopsOnRelease()
	{
		var (_, clientMods, match, scene, _, _) = StartGameScene(mapWidth: 64, mapHeight: 64);
		try
		{
			var mapBounds = match.GameMap!.Bounds;
			var viewport = new Vector2(_window.Size.Width, _window.Size.Height);
			_client.WorldCamera.Set(new Camera2D(new Vector2(mapBounds.Width / 2f, mapBounds.Height / 2f), Zoom: 2f));
			var startPosition = _client.WorldCamera.Current.Position;
			var halfView = _client.WorldCamera.Current.WorldSize(viewport) / 2f;

			var input = new InputState();
			input.BeginFrame();
			input.OnMouseMoved(500f, 360f);
			input.OnMouseButtonDown(MouseButton.Right);
			Assert.True(scene.HandleInput(input));
			Assert.True(scene.IsPanningCamera);

			// Move pointer right by 100px, down by 60px at zoom=2 -> camera moves left by 50, up by 30.
			input.BeginFrame();
			input.OnMouseMoved(600f, 420f);
			Assert.True(scene.HandleInput(input));

			var panned = _client.WorldCamera.Current.Position;
			Assert.Equal(startPosition.X - 50f, panned.X, 2);
			Assert.Equal(startPosition.Y - 30f, panned.Y, 2);

			// Drag huge distance toward top-left to verify camera viewport stays within map bounds.
			input.BeginFrame();
			input.OnMouseMoved(10000f, 10000f);
			scene.HandleInput(input);
			Assert.Equal(mapBounds.Left + halfView.X, _client.WorldCamera.Current.Position.X, 2);
			Assert.Equal(mapBounds.Top + halfView.Y, _client.WorldCamera.Current.Position.Y, 2);
			var topLeftBounds = _client.WorldCamera.Current.WorldBounds(viewport);
			Assert.Equal(mapBounds.Left, topLeftBounds.Left, 2);
			Assert.Equal(mapBounds.Top, topLeftBounds.Top, 2);

			// Drag huge distance toward bottom-right to verify bottom/right viewport edges stay within map bounds.
			input.BeginFrame();
			input.OnMouseMoved(-10000f, -10000f);
			scene.HandleInput(input);
			Assert.Equal(mapBounds.Right - halfView.X, _client.WorldCamera.Current.Position.X, 2);
			Assert.Equal(mapBounds.Bottom - halfView.Y, _client.WorldCamera.Current.Position.Y, 2);
			var bottomRightBounds = _client.WorldCamera.Current.WorldBounds(viewport);
			Assert.Equal(mapBounds.Right, bottomRightBounds.Right, 2);
			Assert.Equal(mapBounds.Bottom, bottomRightBounds.Bottom, 2);

			// Release stops panning.
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Right);
			Assert.True(scene.HandleInput(input));
			Assert.False(scene.IsPanningCamera);

			var releasedPos = _client.WorldCamera.Current.Position;
			input.BeginFrame();
			input.OnMouseMoved(100f, 100f);
			scene.HandleInput(input);
			Assert.Equal(releasedPos, _client.WorldCamera.Current.Position);
		}
		finally
		{
			scene.Exit();
			clientMods.Dispose();
		}
	}

	[Fact]
	public void MinZoomAdaptsToWideAndSmallMapsAndClampsInitialCamera()
	{
		// Wide map: 128x32 tiles -> 4096x1024 on 1280x720 viewport -> fit zoom limited by width (1280/4096)
		var (_, wideClientMods, _, wideScene, _, _) = StartGameScene(mapWidth: 128, mapHeight: 32);
		try
		{
			var expectedWideMinZoom = 1280f / 4096f;
			Assert.Equal(expectedWideMinZoom, wideScene.MinZoom, 4);

			var zoomOut = new InputState();
			zoomOut.BeginFrame();
			zoomOut.OnMouseMoved(640f, 360f);
			zoomOut.OnScroll(-100f);
			wideScene.HandleInput(zoomOut);

			var wideCamera = _client.WorldCamera.Current;
			Assert.Equal(expectedWideMinZoom, wideCamera.Zoom, 4);
			Assert.Equal(2048f, wideCamera.Position.X, 2);
			Assert.Equal(512f, wideCamera.Position.Y, 2);
		}
		finally
		{
			wideScene.Exit();
			wideClientMods.Dispose();
		}

		// Small map: 16x16 tiles -> 512x512 on 1280x720 viewport -> initial zoom clamped up to 720/512
		var (_, smallClientMods, _, smallScene, _, _) = StartGameScene(mapWidth: 16, mapHeight: 16);
		try
		{
			var expectedSmallMinZoom = 720f / 512f;
			Assert.Equal(expectedSmallMinZoom, smallScene.MinZoom, 4);

			var smallCamera = _client.WorldCamera.Current;
			Assert.Equal(expectedSmallMinZoom, smallCamera.Zoom, 4);
			Assert.Equal(256f, smallCamera.Position.X, 2);
			Assert.Equal(256f, smallCamera.Position.Y, 2);
		}
		finally
		{
			smallScene.Exit();
			smallClientMods.Dispose();
		}
	}

	[Fact]
	public void CameraPanCentersOversizedAxisAndClampsUndersizedAxis()
	{
		// 64x64 map (2048x2048) on 1280x720 viewport at zoom=0.5 -> WorldSize is 2560x1440.
		// X exceeds map width so stays centered at 1024; Y is smaller so clamps to [720, 1328].
		var (_, clientMods, match, scene, _, _) = StartGameScene(mapWidth: 64, mapHeight: 64);
		try
		{
			var mapBounds = match.GameMap!.Bounds;
			var viewport = new Vector2(_window.Size.Width, _window.Size.Height);
			_client.WorldCamera.Set(new Camera2D(new Vector2(1024f, 1024f), Zoom: 0.5f));

			var input = new InputState();
			input.BeginFrame();
			input.OnMouseMoved(640f, 360f);
			input.OnMouseButtonDown(MouseButton.Right);
			Assert.True(scene.HandleInput(input));

			// Pan far toward top-left
			input.BeginFrame();
			input.OnMouseMoved(10000f, 10000f);
			scene.HandleInput(input);
			var topCamera = _client.WorldCamera.Current;
			Assert.Equal(1024f, topCamera.Position.X, 2);
			Assert.Equal(720f, topCamera.Position.Y, 2);
			Assert.Equal(mapBounds.Top, topCamera.WorldBounds(viewport).Top, 2);

			// Pan far toward bottom-right
			input.BeginFrame();
			input.OnMouseMoved(-10000f, -10000f);
			scene.HandleInput(input);
			var bottomCamera = _client.WorldCamera.Current;
			Assert.Equal(1024f, bottomCamera.Position.X, 2);
			Assert.Equal(1328f, bottomCamera.Position.Y, 2);
			Assert.Equal(mapBounds.Bottom, bottomCamera.WorldBounds(viewport).Bottom, 2);
		}
		finally
		{
			scene.Exit();
			clientMods.Dispose();
		}
	}

	[Fact]
	public void WindowResizeUpdatesMinZoomAndReclampsCamera()
	{
		var (_, clientMods, _, scene, _, _) = StartGameScene(mapWidth: 64, mapHeight: 64);
		try
		{
			var zoomOut = new InputState();
			zoomOut.BeginFrame();
			zoomOut.OnMouseMoved(640f, 360f);
			zoomOut.OnScroll(-100f);
			scene.HandleInput(zoomOut);
			Assert.Equal(720f / 2048f, _client.WorldCamera.Current.Zoom, 4);

			_window.Size = new Size(1920, 1080);
			scene.Update(new LogicTime(1, GameLoop.DefaultFixedStep, Fixed64.Zero), new InputState());

			var expectedMinZoom = 1080f / 2048f;
			Assert.Equal(expectedMinZoom, scene.MinZoom, 4);
			var camera = _client.WorldCamera.Current;
			Assert.Equal(expectedMinZoom, camera.Zoom, 4);
			Assert.Equal(1024f, camera.Position.X, 2);
			Assert.Equal(1024f, camera.Position.Y, 2);
		}
		finally
		{
			scene.Exit();
			clientMods.Dispose();
		}
	}

	[Fact]
	public void LeftButtonSelectionSupportsBoxClickAdditiveFilteringAndDeadPruning()
	{
		var (session, clientMods, _, scene, loop, localPlayerId) = StartGameScene();
		try
		{
			var world = loop.World!;
			var unitDef = session.Content.Store.Resolve<EntityDef>("base:entity/nns-baseInfantry");
			var center = _client.WorldCamera.Current.Position;

			var ally1 = SpawnUnit(world, unitDef, center.X - 50f, center.Y - 20f, localPlayerId);
			var ally2 = SpawnUnit(world, unitDef, center.X + 40f, center.Y + 20f, localPlayerId);
			var farAlly = SpawnUnit(world, unitDef, center.X + 350f, center.Y + 200f, localPlayerId);
			var enemy = SpawnUnit(world, unitDef, center.X, center.Y, localPlayerId + 1);
			var deadAlly = SpawnUnit(world, unitDef, center.X + 10f, center.Y + 10f, localPlayerId);
			Assert.True(world.Units.TryResolve(world.World, deadAlly, out var deadEntity));
			deadEntity.Set(new HealthComponent { Health = 0 });

			var viewport = new Vector2(_window.Size.Width, _window.Size.Height);
			var camera = _client.WorldCamera.Current;
			var boxStart = camera.WorldToScreen(center + new Vector2(-100f, -80f), viewport);
			var boxEnd = camera.WorldToScreen(center + new Vector2(100f, 80f), viewport);

			var input = new InputState();
			input.BeginFrame();
			input.OnMouseMoved(boxStart.X, boxStart.Y);
			input.OnMouseButtonDown(MouseButton.Left);
			Assert.True(scene.HandleInput(input));
			Assert.True(scene.IsBoxSelecting);

			input.BeginFrame();
			input.OnMouseMoved(boxEnd.X, boxEnd.Y);
			Assert.True(scene.HandleInput(input));
			Assert.NotNull(scene.SelectionBoxWorld);

			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Left);
			Assert.True(scene.HandleInput(input));
			Assert.False(scene.IsBoxSelecting);
			Assert.Null(scene.SelectionBoxWorld);

			Assert.Equal(2, scene.SelectedUnits.Count);
			Assert.Contains(ally1, scene.SelectedUnits);
			Assert.Contains(ally2, scene.SelectedUnits);
			Assert.DoesNotContain(enemy, scene.SelectedUnits);
			Assert.DoesNotContain(deadAlly, scene.SelectedUnits);
			Assert.DoesNotContain(farAlly, scene.SelectedUnits);

			// Shift + single click adds farAlly.
			var farScreen = camera.WorldToScreen(center + new Vector2(350f, 200f), viewport);
			input.BeginFrame();
			input.OnKeyDown(Key.LShift);
			input.OnMouseMoved(farScreen.X, farScreen.Y);
			input.OnMouseButtonDown(MouseButton.Left);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Left);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnKeyUp(Key.LShift);
			scene.HandleInput(input);

			Assert.Equal(3, scene.SelectedUnits.Count);
			Assert.Contains(farAlly, scene.SelectedUnits);

			// Killing a selected unit prunes it on Update.
			Assert.True(world.Units.TryResolve(world.World, ally1, out var ally1Entity));
			ally1Entity.Set(new HealthComponent { Health = 0 });
			scene.Update(new LogicTime(1, GameLoop.DefaultFixedStep, Fixed64.Zero), new InputState());
			Assert.Equal(2, scene.SelectedUnits.Count);
			Assert.DoesNotContain(ally1, scene.SelectedUnits);

			// Empty single click clears selection.
			var emptyScreen = camera.WorldToScreen(center + new Vector2(-400f, -250f), viewport);
			input.BeginFrame();
			input.OnMouseMoved(emptyScreen.X, emptyScreen.Y);
			input.OnMouseButtonDown(MouseButton.Left);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Left);
			scene.HandleInput(input);

			Assert.Empty(scene.SelectedUnits);
		}
		finally
		{
			scene.Exit();
			clientMods.Dispose();
		}
	}

	[Fact]
	public void HudWidgetsBlockZoomPanAndBoxSelectUnderneath()
	{
		var (_, clientMods, _, scene, _, _) = StartGameScene();
		try
		{
			var button = new ColoredButton { Name = "blocker" };
			button.SetAnchored(Vector2.Zero, new Vector2(20f, 20f), new Vector2(120f, 60f));
			scene.HudRoot.Add(button);

			var initialCamera = _client.WorldCamera.Current;
			var inside = new Vector2(60f, 45f);

			var input = new InputState();
			input.BeginFrame();
			input.OnMouseMoved(inside.X, inside.Y);
			input.OnScroll(3f);
			Assert.True(scene.HandleInput(input));
			Assert.Equal(initialCamera.Zoom, _client.WorldCamera.Current.Zoom);

			input.BeginFrame();
			input.OnMouseButtonDown(MouseButton.Right);
			Assert.True(scene.HandleInput(input));
			Assert.False(scene.IsPanningCamera);
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Right);
			scene.HandleInput(input);

			input.BeginFrame();
			input.OnMouseButtonDown(MouseButton.Left);
			Assert.True(scene.HandleInput(input));
			Assert.False(scene.IsBoxSelecting);
		}
		finally
		{
			scene.Exit();
			clientMods.Dispose();
		}
	}

	[Fact]
	public void ModDefaultKeyBindingDispatchesAndSupportsRebindAndResetInGameScene()
	{
		var (session, clientMods, _, scene, loop, localPlayerId) = StartGameScene();
		try
		{
			var world = loop.World!;
			var unitDef = session.Content.Store.Resolve<EntityDef>("base:entity/nns-baseInfantry");
			var center = _client.WorldCamera.Current.Position;

			var ally = SpawnUnit(world, unitDef, center.X, center.Y, localPlayerId);
			var viewport = new Vector2(_window.Size.Width, _window.Size.Height);
			var allyScreen = _client.WorldCamera.Current.WorldToScreen(center, viewport);

			// Select the unit via single click (no manual KeyBindings.Bind needed).
			var input = new InputState();
			input.BeginFrame();
			input.OnMouseMoved(allyScreen.X, allyScreen.Y);
			input.OnMouseButtonDown(MouseButton.Left);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Left);
			scene.HandleInput(input);
			Assert.Equal([ally], scene.SelectedUnits);

			// Default binding C -> CustomOrderCommand(1)
			input.BeginFrame();
			input.OnKeyDown(Key.C);
			Assert.True(scene.HandleInput(input));

			var commands = GetQueuedCommands(loop.Input);
			var customCommand = Assert.IsType<CustomOrderCommand>(Assert.Single(commands));
			Assert.Equal(1, customCommand.Tag);

			// Rebind custom:order to V -> C no longer dispatches, V dispatches.
			_client.KeyBindings.Rebind("custom:order", InputChord.FromKey(Key.V));
			input.OnKeyUp(Key.C);
			input.BeginFrame();
			input.OnKeyDown(Key.C);
			Assert.False(scene.HandleInput(input));
			Assert.Single(commands);

			input.OnKeyUp(Key.C);
			input.BeginFrame();
			input.OnKeyDown(Key.V);
			Assert.True(scene.HandleInput(input));
			Assert.Equal(2, commands.Count);
			Assert.Equal(1, Assert.IsType<CustomOrderCommand>(commands[1]).Tag);

			// Reset to default -> C dispatches again.
			Assert.True(_client.KeyBindings.ResetToDefault("custom:order"));
			input.OnKeyUp(Key.V);
			input.BeginFrame();
			input.OnKeyDown(Key.C);
			Assert.True(scene.HandleInput(input));
			Assert.Equal(3, commands.Count);
			Assert.Equal(1, Assert.IsType<CustomOrderCommand>(commands[2]).Tag);
		}
		finally
		{
			scene.Exit();
			clientMods.Dispose();
		}
	}

	[Fact]
	public void WorldSelectionRendererDrawsSelectionRingsAndBoxBatches()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
		});

		var map = GameMap.Build(new Map(16, 16), session.Content);
		using var world = new GameWorld(map, session.Content);
		var unitDef = session.Content.Store.Resolve<EntityDef>("base:entity/nns-baseInfantry");
		var unit = SpawnUnit(world, unitDef, 128f, 128f, ownerPlayerId: 0);

		var target = new FakeRenderTarget { Size = new Vector2u(800, 600) };
		var renderer = new WorldSelectionRenderer(target);

		renderer.Draw(new Camera2D(new Vector2(128f, 128f)), world, [unit], new RectangleF(100f, 100f, 60f, 50f));

		Assert.Equal(2, target.VertexBatches.Count);
		Assert.Equal(PrimitiveType.Triangles, target.VertexBatches[0].Type);
		Assert.Equal(6, target.VertexBatches[0].Vertices.Length);
		Assert.Equal(PrimitiveType.Lines, target.VertexBatches[1].Type);
		// 32 ring segments * 2 vertices + 4 box edges * 2 vertices = 72 vertices
		Assert.Equal(72, target.VertexBatches[1].Vertices.Length);

		renderer.Reset();
	}

	[Fact]
	public void CameraInitializesAtLocalPlayerSpawnPointOrFallsBackToMapCenter()
	{
		var map = new Map(128, 128);
		map.Regions.Add(new RegionDef
		{
			Id = "p0",
			Shape = new PointRegionShapeDef { Position = new Vector2d((Fixed64)1000, (Fixed64)1200) },
		});
		map.Triggers.Add(new TriggerDef
		{
			Id = "spawn",
			Events = [new MapStartEventDef()],
			Actions = [new PlayerSpawnPointActionDef { At = "p0", Owner = 0 }],
		});

		var (_, spawnClientMods, _, spawnScene, _, _) = StartGameScene(customMap: map);
		try
		{
			var cam = _client.WorldCamera.Current;
			Assert.Equal(1000f, cam.Position.X, 1);
			Assert.Equal(1200f, cam.Position.Y, 1);
		}
		finally
		{
			spawnScene.Exit();
			spawnClientMods.Dispose();
		}

		// Without spawn point -> falls back to map center.
		var (_, centerClientMods, _, centerScene, _, _) = StartGameScene(mapWidth: 64, mapHeight: 64);
		try
		{
			var cam = _client.WorldCamera.Current;
			Assert.Equal(1024f, cam.Position.X, 1);
			Assert.Equal(1024f, cam.Position.Y, 1);
		}
		finally
		{
			centerScene.Exit();
			centerClientMods.Dispose();
		}
	}

	[Fact]
	public void RightClickIssuesMoveOnGroundAttackOnVisibleEnemyAndNeverLocksThroughFog()
	{
		var (session, clientMods, _, scene, loop, localPlayerId) = StartGameScene(
			rules: new MatchRules(FogOfWarEnabled: true, SandboxMode: false));
		try
		{
			var world = loop.World!;
			world.Players.SetTeam(localPlayerId, 0);
			world.Players.SetTeam(localPlayerId + 1, 1);

			var unitDef = session.Content.Store.Resolve<EntityDef>("base:entity/nns-baseInfantry");
			var center = _client.WorldCamera.Current.Position;
			var viewport = new Vector2(_window.Size.Width, _window.Size.Height);
			var camera = _client.WorldCamera.Current;

			var ally = SpawnUnit(world, unitDef, center.X, center.Y, localPlayerId);
			var visibleEnemy = SpawnUnit(world, unitDef, center.X + 100f, center.Y, localPlayerId + 1);
			var hiddenEnemy = SpawnUnit(world, unitDef, center.X + 500f, center.Y, localPlayerId + 1);
			FogOfWarService.GetOrCreate(world).Refresh(world);

			// Select ally.
			var allyScreen = camera.WorldToScreen(center, viewport);
			var input = new InputState();
			input.BeginFrame();
			input.OnMouseMoved(allyScreen.X, allyScreen.Y);
			input.OnMouseButtonDown(MouseButton.Left);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Left);
			scene.HandleInput(input);
			Assert.Equal([ally], scene.SelectedUnits);

			// Right-click ground -> Move command.
			var groundScreen = camera.WorldToScreen(center + new Vector2(0f, 120f), viewport);
			input.BeginFrame();
			input.OnMouseMoved(groundScreen.X, groundScreen.Y);
			input.OnMouseButtonDown(MouseButton.Right);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Right);
			scene.HandleInput(input);

			var commands = GetQueuedCommands(loop.Input);
			var moveCmd = Assert.IsType<WaypointCommand>(Assert.Single(commands));
			Assert.Equal(WaypointType.Move, moveCmd.Type);
			Assert.IsType<GroundTarget>(moveCmd.Target);

			// Right-click visible enemy -> Attack command.
			var visibleEnemyScreen = camera.WorldToScreen(center + new Vector2(100f, 0f), viewport);
			input.BeginFrame();
			input.OnMouseMoved(visibleEnemyScreen.X, visibleEnemyScreen.Y);
			input.OnMouseButtonDown(MouseButton.Right);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Right);
			scene.HandleInput(input);

			Assert.Equal(2, commands.Count);
			var attackCmd = Assert.IsType<WaypointCommand>(commands[1]);
			Assert.Equal(WaypointType.Attack, attackCmd.Type);
			Assert.Equal(visibleEnemy, Assert.IsType<UnitTarget>(attackCmd.Target).Unit);

			// Right-click hidden enemy inside fog -> Move command (cannot lock through fog!).
			var hiddenEnemyScreen = camera.WorldToScreen(center + new Vector2(500f, 0f), viewport);
			input.BeginFrame();
			input.OnMouseMoved(hiddenEnemyScreen.X, hiddenEnemyScreen.Y);
			input.OnMouseButtonDown(MouseButton.Right);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Right);
			scene.HandleInput(input);

			Assert.Equal(3, commands.Count);
			var fogMoveCmd = Assert.IsType<WaypointCommand>(commands[2]);
			Assert.Equal(WaypointType.Move, fogMoveCmd.Type);
			Assert.IsType<GroundTarget>(fogMoveCmd.Target);
			Assert.NotEqual(hiddenEnemy, fogMoveCmd.Target is UnitTarget ut ? ut.Unit : UnitId.Invalid);

			// Right-click drag >= 4px pans without issuing an extra order.
			input.BeginFrame();
			input.OnMouseMoved(400f, 300f);
			input.OnMouseButtonDown(MouseButton.Right);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnMouseMoved(450f, 340f);
			scene.HandleInput(input);
			input.BeginFrame();
			input.OnMouseButtonUp(MouseButton.Right);
			scene.HandleInput(input);

			Assert.Equal(3, commands.Count);
		}
		finally
		{
			scene.Exit();
			clientMods.Dispose();
		}
	}

	[Fact]
	public void WarSandboxHudOverlayOnlyActivatesInSandboxModeAndExposesControls()
	{
		var (_, normalClientMods, _, normalScene, _, _) = StartGameScene(
			rules: new MatchRules(FogOfWarEnabled: true, SandboxMode: false));
		try
		{
			Assert.Null(normalScene.HudRoot.Find("warSandboxPanel"));
		}
		finally
		{
			normalScene.Exit();
			normalClientMods.Dispose();
		}

		var (_, sandboxClientMods, _, sandboxScene, loop, _) = StartGameScene(
			rules: new MatchRules(FogOfWarEnabled: false, SandboxMode: true));
		try
		{
			var panel = sandboxScene.HudRoot.Find("warSandboxPanel");
			Assert.NotNull(panel);
			var fogSwitch = sandboxScene.HudRoot.Find<Switch>("sandboxFogSwitch");
			Assert.NotNull(fogSwitch);
			Assert.False(fogSwitch.IsChecked);

			fogSwitch.IsChecked = true;
			var commands = GetQueuedCommands(loop.Input);
			var fogCmd = Assert.IsType<SetFogOfWarCommand>(Assert.Single(commands));
			Assert.True(fogCmd.Enabled);
		}
		finally
		{
			sandboxScene.Exit();
			sandboxClientMods.Dispose();
		}
	}

	[Fact]
	public void SimulationRenderClockProducesMonotonicSmoothMotionAcrossRefreshRatesAndDoublePumps()
	{
		var stepDuration = GameLoop.DefaultFixedStep;
		const double stepSeconds = 0.1;
		const double speedPerTick = 10.0;
		const double speedPerSecond = speedPerTick / stepSeconds;

		double[] frameRates = [60.0, 75.0];
		foreach (var hz in frameRates)
		{
			var frameDeltaSeconds = 1.0 / hz;
			var frameDelta = (Fixed64)frameDeltaSeconds;
			var clock = new SimulationRenderClock(stepDuration);

			var simTime = 0.0;
			var nextTickTime = stepSeconds;
			var prevPos = (Fixed64)0;
			var currPos = (Fixed64)0;
			double? lastRendered = null;
			var expectedStepDelta = speedPerSecond * frameDeltaSeconds;

			for (var frame = 0; frame < 60; frame++)
			{
				simTime += frameDeltaSeconds;
				var stepped = false;
				while (simTime + 1e-9 >= nextTickTime)
				{
					// Simulate Update() pumping a tick before Draw() runs on the same frame.
					prevPos = currPos;
					currPos += (Fixed64)speedPerTick;
					clock.RecordSteps(1);
					nextTickTime += stepSeconds;
					stepped = true;
				}

				var alpha = clock.Advance(frameDelta);
				var rendered = (double)FixedMath.Lerp(prevPos, currPos, alpha);

				if (lastRendered is { } previous)
				{
					Assert.True(rendered >= previous - 0.001,
						$"Backward snap at {hz}Hz frame {frame}: {previous} -> {rendered} (alpha={(double)alpha}, stepped={stepped})");
					// Once the unit has started moving (frame > first tick), per-frame displacement stays smooth.
					if (prevPos > Fixed64.Zero)
					{
						var delta = rendered - previous;
						Assert.InRange(delta, -0.001, expectedStepDelta * 1.5);
					}
				}

				lastRendered = rendered;
			}
		}

		// Mid-cycle tick arrival never snaps backward either.
		{
			var clock = new SimulationRenderClock(stepDuration);
			var prevPos = (Fixed64)0;
			var currPos = (Fixed64)10;
			var frameDelta = (Fixed64)0.016;

			var a1 = clock.Advance(frameDelta);
			var a2 = clock.Advance(frameDelta);
			var beforeTick = (double)FixedMath.Lerp(prevPos, currPos, a2);
			Assert.True(a2 > a1);

			prevPos = currPos;
			currPos += (Fixed64)10;
			clock.RecordSteps(1);
			var a3 = clock.Advance(frameDelta);
			var afterTick = (double)FixedMath.Lerp(prevPos, currPos, a3);
			Assert.True(afterTick >= beforeTick);
		}
	}

	[Fact]
	public void WorldSelectionRendererInterpolatesAtZeroAlphaAndUsesPositionWhenOmitted()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
		});

		var map = GameMap.Build(new Map(16, 16), session.Content);
		using var world = new GameWorld(map, session.Content);
		var unitDef = session.Content.Store.Resolve<EntityDef>("base:entity/nns-baseInfantry");
		var unit = SpawnUnit(world, unitDef, 120f, 100f, ownerPlayerId: 0);
		Assert.True(world.Units.TryResolve(world.World, unit, out var entity));

		var transform = entity.Get<TransformComponent>();
		transform.PreviousPosition = new Vector2d((Fixed64)100, (Fixed64)100);
		transform.Position = new Vector2d((Fixed64)120, (Fixed64)100);
		entity.Set(transform);

		var camera = new Camera2D(new Vector2(110f, 100f));

		var zeroTarget = new FakeRenderTarget { Size = new Vector2u(800, 600) };
		using var zeroRenderer = new WorldSelectionRenderer(zeroTarget);
		zeroRenderer.Draw(camera, world, [unit], selectionBoxWorld: null, alpha: Fixed64.Zero);

		Assert.Single(zeroTarget.VertexBatches);
		var zeroCenterX = AverageVertexX(zeroTarget.VertexBatches[0].Vertices);
		Assert.InRange(zeroCenterX, 99.5f, 100.5f);

		var omittedTarget = new FakeRenderTarget { Size = new Vector2u(800, 600) };
		using var omittedRenderer = new WorldSelectionRenderer(omittedTarget);
		omittedRenderer.Draw(camera, world, [unit], selectionBoxWorld: null);

		Assert.Single(omittedTarget.VertexBatches);
		var omittedCenterX = AverageVertexX(omittedTarget.VertexBatches[0].Vertices);
		Assert.InRange(omittedCenterX, 119.5f, 120.5f);
	}

	[Fact]
	public void GameSceneRenderAlphaIgnoresOutOfPhaseWindowLoopAlpha()
	{
		var (session, clientMods, _, scene, _, _) = StartGameScene();
		try
		{
			session.Assets.TryRegister(ShaderOperatorBuilder.Build);
			_client.Assets.AttachReader(session.Assets);
			using var glContext = new RenderTexture(new Vector2u(64, 64));

			double[] outOfPhaseAlphas = [0.9, 0.05, 0.8, 0.1, 0.95];
			var frameDelta = (Fixed64)0.016;
			var lastAlpha = Fixed64.Zero;

			for (var i = 0; i < outOfPhaseAlphas.Length; i++)
			{
				scene.Draw(new RenderTime(i, (Fixed64)outOfPhaseAlphas[i], frameDelta, (Fixed64)(i * 0.016)));
				var currentAlpha = scene.RenderAlpha;
				Assert.True(currentAlpha >= lastAlpha,
					$"RenderAlpha snapped backward on frame {i}: {(double)lastAlpha} -> {(double)currentAlpha}");
				lastAlpha = currentAlpha;
			}

			Assert.InRange((double)lastAlpha, 0.78, 0.82);
		}
		finally
		{
			scene.Exit();
			clientMods.Dispose();
		}
	}

	private static float AverageVertexX(Vertex[] vertices)
	{
		var sum = 0f;
		for (var i = 0; i < vertices.Length; i++)
			sum += vertices[i].Position.X;
		return sum / vertices.Length;
	}
}
