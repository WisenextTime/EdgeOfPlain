using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using System.Reflection;
using System.Threading;
using Arch.Core.Extensions;
using EdgeOfPlain.Client.Api.Input;
using EdgeOfPlain.Client.Input;
using EdgeOfPlain.Client.Api.Mods;
using EdgeOfPlain.Client.Mods;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Scenes;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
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
		StartGameScene(int mapWidth = 64, int mapHeight = 64)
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

		match.StartMatch(new Map(mapWidth, mapHeight));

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
		var (_, clientMods, _, scene, _, _) = StartGameScene();
		try
		{
			var viewport = new Vector2(_window.Size.Width, _window.Size.Height);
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

			// Clamp to MinZoom
			var clampMin = new InputState();
			clampMin.BeginFrame();
			clampMin.OnMouseMoved(cursor.X, cursor.Y);
			clampMin.OnScroll(-100f);
			scene.HandleInput(clampMin);
			Assert.Equal(scene.MinZoom, _client.WorldCamera.Current.Zoom, 4);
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
			_client.WorldCamera.Set(new Camera2D(new Vector2(mapBounds.Width / 2f, mapBounds.Height / 2f), Zoom: 2f));
			var startPosition = _client.WorldCamera.Current.Position;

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

			// Drag huge distance to verify clamping to map bounds (0..mapBounds.Right/Bottom).
			input.BeginFrame();
			input.OnMouseMoved(10000f, 10000f);
			scene.HandleInput(input);
			Assert.Equal(mapBounds.Left, _client.WorldCamera.Current.Position.X, 2);
			Assert.Equal(mapBounds.Top, _client.WorldCamera.Current.Position.Y, 2);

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
}
