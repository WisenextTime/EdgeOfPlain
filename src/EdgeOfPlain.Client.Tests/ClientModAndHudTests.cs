using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading;
using EdgeOfPlain.Client.Api.Mods;
using EdgeOfPlain.Client.Mods;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Client.Scenes;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Hud;
using EdgeOfPlain.Client.Api.UI.Widgets;
using UiLabel = EdgeOfPlain.Client.Api.UI.Widgets.Label;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using FixedMathSharp;
using SFML.System;
using Xunit;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Client.Tests;

public sealed class ClientModAndHudTests : IDisposable
{
	private readonly UiFonts _fonts = new();
	private readonly FakeRenderTarget _target = new() { Size = new Vector2u(1280, 720) };
	private readonly FakeUiSurface _ui = new(new Vector2u(1280, 720));
	private readonly FakeGameWindow _window = new();
	private readonly ClientContext _client;

	public ClientModAndHudTests()
	{
		_client = new ClientContext(_window, _fonts, _target, _ui);
	}

	public void Dispose()
	{
		_client.Dispose();
		_fonts.Dispose();
	}

	private struct PingCommand : INetworkCommand
	{
		public int Value;
		public void Serialize(CommandWriter writer) => writer.WriteInt32(Value);
		public void Deserialize(CommandReader reader) => Value = reader.ReadInt32();
	}

	private sealed class PingApplier : ICommandApplier<PingCommand>
	{
		public void Apply(GameWorld world, in PingCommand command) { }
	}

	private sealed class PingMod : Mod
	{
		public override ModInfo ModInfo { get; } = new("base", new Version(1, 0, 0));

		public override void InitMod(ModContext context)
		{
			context.AddApplier(new PingApplier());
		}
	}

	private sealed class CustomFactionWidget : UiElement
	{
		public string LabelText { get; set; } = string.Empty;
	}

	private sealed class TestClientMod : ClientMod
	{
		public override ModInfo ModInfo { get; } = new("testfaction", new Version(1, 0, 0));

		public override void InitClient(ClientModContext context)
		{
			context.RegisterWidget("FactionOrb", _ => new CustomFactionWidget());
			context.RegisterTheme("faction", new UiTheme().SetColor("orbColor", ColorF.Cyan));
			context.RegisterHud("terran", _ => new RecordingHud("terran"));
			context.RegisterHud("zerg", _ => new RecordingHud("zerg"));
			context.RegisterHudOverlay("banner", _ => new RecordingOverlay(), order: 10);
			context.SetActiveHudKeyResolver(_ => "terran");
		}
	}

	private sealed class RecordingHud(string key) : IGameHud
	{
		public string Key { get; } = key;
		public int Updates { get; private set; }

		public void Build(GameHudContext context)
		{
			var button = new ColoredButton { Name = $"cmdButton_{Key}" };
			button.SetAnchored(Vector2.Zero, new Vector2(10f, 10f), new Vector2(120f, 40f));
			button.Clicked += _ => context.SubmitCommand(new PingCommand { Value = 77 });
			context.HudContainer.Add(button);
		}

		public void Update(GameHudContext context, LogicTime time) => Updates++;

		public void Dispose() { }
	}

	private sealed class RecordingOverlay : IGameHudOverlay
	{
		public void Build(GameHudContext context, UiElement container)
		{
			var overlayButton = new ColoredButton { Name = "overlayButton" };
			overlayButton.SetAnchored(Vector2.Zero, new Vector2(200f, 10f), new Vector2(80f, 32f));
			container.Add(overlayButton);
		}

		public void Dispose() { }
	}

	private sealed class TestInputState : IInputState
	{
		public Vector2 MousePosition { get; set; }
		public Vector2 MouseDelta => Vector2.Zero;
		public float ScrollDelta => 0f;
		public bool LeftDown { get; set; }
		public bool LeftPressed { get; set; }
		public bool LeftReleased { get; set; }

		public bool IsKeyDown(Key key) => false;
		public bool WasKeyPressed(Key key) => false;
		public bool WasKeyReleased(Key key) => false;

		public bool IsMouseButtonDown(MouseButton button) => button == MouseButton.Left && LeftDown;
		public bool WasMouseButtonPressed(MouseButton button) => button == MouseButton.Left && LeftPressed;
		public bool WasMouseButtonReleased(MouseButton button) => button == MouseButton.Left && LeftReleased;
		public string TextInput => string.Empty;
	}

	[Fact]
	public void BuiltInClientModRegistersAndRollsBackCleanly()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BuiltInMods = [new PingMod()],
			LoadModPackages = false,
		});

		var clientSession = ClientModHost.Load(_client, session, [new TestClientMod()]);
		_client.AttachSession(session, clientSession);

		Assert.True(_client.Themes.TryGet("testfaction:faction", out _));
		Assert.True(_client.Huds.TryResolveHud("testfaction:terran", out _));
		Assert.Single(_client.Huds.GetOverlays());
		Assert.NotNull(_client.Huds.ActiveHudKeyResolver);

		var root = _client.UiXml.LoadFromXml("<FactionOrb name=\"orb\" labelText=\"Ready\" />");
		Assert.IsType<CustomFactionWidget>(root.Find("orb"));

		clientSession.Dispose();

		Assert.False(_client.Themes.TryGet("testfaction:faction", out _));
		Assert.False(_client.Huds.TryResolveHud("testfaction:terran", out _));
		Assert.Empty(_client.Huds.GetOverlays());
		Assert.Null(_client.Huds.ActiveHudKeyResolver);
		Assert.Throws<FormatException>(() => _client.UiXml.LoadFromXml("<FactionOrb />"));
	}

	[Fact]
	public void GameSceneBuildsInteractiveHudSubmitsCommandAndSwitchesHud()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BuiltInMods = [new PingMod()],
			LoadModPackages = false,
		});

		using var clientSession = ClientModHost.Load(_client, session, [new TestClientMod()]);
		_client.AttachSession(session, clientSession);

		using var match = MatchSession.Host(session.Content, "Tester", port: 0, local: true);
		var scene = new GameScene(_client, match);
		var manager = new SceneManager();
		scene.Enter(new SceneContext(_window, manager));

		Assert.Equal("terran", scene.HudKey);
		Assert.NotNull(scene.HudRoot.Find("cmdButton_terran"));
		Assert.NotNull(scene.HudRoot.Find("overlayButton"));

		// Clicking empty world space passes through (returns false).
		var input = new TestInputState { MousePosition = new Vector2(900f, 500f), LeftDown = true, LeftPressed = true };
		Assert.False(scene.HandleInput(input));

		// Clicking the custom HUD button consumes input and submits a network command.
		Assert.True(scene.HandleInput(new TestInputState { MousePosition = new Vector2(40f, 25f), LeftDown = true, LeftPressed = true }));
		Assert.True(scene.HandleInput(new TestInputState { MousePosition = new Vector2(40f, 25f), LeftDown = false, LeftReleased = true }));

		// Verify command was queued via MatchLoop.Input by reflecting count.
		var loopField = typeof(GameScene).GetField("_loop", BindingFlags.NonPublic | BindingFlags.Instance)!;
		var loop = (MatchLoop)loopField.GetValue(scene)!;
		Assert.Equal(1, loop.Input.Count);

		// Switching HUD key rebuilds the HUD tree cleanly.
		scene.SetHudKey("zerg");
		Assert.Equal("zerg", scene.HudKey);
		Assert.Null(scene.HudRoot.Find("cmdButton_terran"));
		Assert.NotNull(scene.HudRoot.Find("cmdButton_zerg"));

		scene.Exit();
	}

	[Fact]
	public void ZipPackageWithClientModLoadsThemeAndHudAndReleasesHandles()
	{
		var rootDir = Path.Combine(Path.GetTempPath(), "EdgeOfPlain.ClientModZipTests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(rootDir);

		try
		{
			var dataDir = Path.Combine(rootDir, "data");
			var modDir = Path.Combine(rootDir, "mods");
			Directory.CreateDirectory(dataDir);
			Directory.CreateDirectory(modDir);

			var clientDllPath = Path.Combine(rootDir, "ZipClientMod.dll");
			EmitClientModAssembly(clientDllPath, "ZipClientMod", "ZipClientMod.Entry");

			var zipPath = Path.Combine(modDir, "faction_ui.zip");
			using (var stream = File.Create(zipPath))
			using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
			{
				WriteZipEntry(archive, "mod.toml", Encoding.UTF8.GetBytes("""
					id = "zipfaction"
					version = "1.0.0"
					"""));
				WriteZipEntry(archive, "Client/ZipClientMod.dll", File.ReadAllBytes(clientDllPath));
				WriteZipEntry(archive, "Asset/Themes/faction.toml", Encoding.UTF8.GetBytes("""
					basePath = "/assets/zipfaction/Textures/ui"
					extends = "default"

					[colors]
					accent = "#FF5500"
					"""));
			}

			var clientRes = new MemoryFileSystem();
			clientRes.CreateDirectory("/Themes");
			clientRes.WriteAllText("/Themes/default.toml", """
				basePath = "/assets/client/Textures/Ui/normal"

				[textures]
				panel = "#panelBox"
				""");

			RunZipClientModSession(dataDir, modDir, clientRes);

			Directory.Delete(modDir, recursive: true);
			Assert.False(Directory.Exists(modDir));
		}
		finally
		{
			for (var i = 0; i < 15 && Directory.Exists(rootDir); i++)
			{
				try
				{
					Directory.Delete(rootDir, recursive: true);
					break;
				}
				catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
				{
					GC.Collect();
					GC.WaitForPendingFinalizers();
					GC.Collect();
				}
			}
		}
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	private static void RunZipClientModSession(string dataDir, string modDir, IFileSystem clientRes)
	{
		using var fonts = new UiFonts();
		var target = new FakeRenderTarget { Size = new Vector2u(800, 600) };
		var ui = new FakeUiSurface(new Vector2u(800, 600));
		using var client = new ClientContext(new FakeGameWindow(), fonts, target, ui);
		var themes = client.Themes;

		var session = EngineHost.Load(new EngineHostOptions
		{
			DataDirectory = dataDir,
			ModDirectory = modDir,
			PrimaryModId = null,
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				[ClientAssets.Namespace] = clientRes,
			},
			ConfigureResourcePipeline = (pipeline, _, assets, _) =>
				ThemeLoader.Register(pipeline, themes, assets),
		});

		client.Themes.ResolveInheritance();
		var clientMods = ClientModHost.Load(client, session);
		client.AttachSession(session, clientMods);

		Assert.Single(clientMods.LoadedMods);
		Assert.Equal("zipfaction", clientMods.LoadedMods[0].ModInfo.Id);
		Assert.True(client.Themes.TryGet("zipfaction:faction", out var factionTheme));
		Assert.Equal(new ColorF(0xFF, 0x55, 0x00, 255), factionTheme.GetColor("accent"));
		Assert.Equal(
			new UPath("/assets/client/Textures/Ui/normal#panelBox"),
			factionTheme.GetTexture(UiThemeKeys.Textures.Panel));
	}

	[Fact]
	public void BaseClientModRegistersExampleHudAndRunsInGameScene()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				[ClientAssets.Namespace] = ClientAssets.Resources,
			},
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
			ConfigureResourcePipeline = (pipeline, files, assets, _) =>
			{
				TextureLoader.Register(pipeline, files, assets, _client.Assets);
				ThemeLoader.Register(pipeline, _client.Themes, assets);
			},
		});

		_client.Themes.ResolveInheritance();
		var clientMods = ClientModHost.Load(_client, session, [new BaseClientMod()]);
		_client.AttachSession(session, clientMods);

		Assert.True(_client.Huds.TryResolveHud("base:example", out _));
		Assert.True(_client.Huds.TryResolveHud("example", out _));

		using var match = MatchSession.Host(session.Content, "Tester", port: 0, local: true);
		var scene = new GameScene(_client, match, hudKey: "base:example");
		var manager = new SceneManager();
		scene.Enter(new SceneContext(_window, manager));

		Assert.Equal("base:example", scene.HudKey);
		var badge = Assert.IsType<Panel>(scene.HudRoot.Find("factionBadgePanel"));
		Assert.Equal(new UPath("/assets/base/Textures/Ui/example#factionBadge"), badge.Texture);
		Assert.Equal("Example Faction Theme", scene.HudRoot.Find<UiLabel>("factionTitle")!.Text);
		Assert.Equal("Tick: 0", scene.HudRoot.Find<UiLabel>("tickLabel")!.Text);

		var actionButton = Assert.IsType<TextureButton>(scene.HudRoot.Find("exampleActionButton"));
		var actionCountLabel = Assert.IsType<UiLabel>(scene.HudRoot.Find("actionCountLabel"));
		Assert.Equal("0", actionCountLabel.Text);

		var clickPos = new Vector2(
			actionButton.Bounds.X + actionButton.Bounds.Width / 2f,
			actionButton.Bounds.Y + actionButton.Bounds.Height / 2f);
		Assert.True(scene.HandleInput(new TestInputState { MousePosition = clickPos, LeftDown = true, LeftPressed = true }));
		Assert.True(scene.HandleInput(new TestInputState { MousePosition = clickPos, LeftDown = false, LeftReleased = true }));
		Assert.Equal("1", actionCountLabel.Text);

		scene.Update(new LogicTime(0, GameLoop.DefaultFixedStep, Fixed64.Zero), new TestInputState());
		Assert.Equal("Tick: 0", scene.HudRoot.Find<UiLabel>("tickLabel")!.Text);

		scene.Exit();

		clientMods.Dispose();
		Assert.False(_client.Huds.TryResolveHud("base:example", out _));
	}

	private sealed class CapturingHud : IGameHud
	{
		public PlayerData? BoundPlayer { get; private set; }
		public FactionDef? BoundFaction { get; private set; }
		public GameMap? BoundMap { get; private set; }
		public UiTheme? BoundTheme { get; private set; }

		public void Build(GameHudContext context) => Capture(context);

		public void Update(GameHudContext context, LogicTime time) => Capture(context);

		public void OnWorldSynchronized(GameHudContext context) => Capture(context);

		private void Capture(GameHudContext context)
		{
			BoundPlayer = context.LocalPlayer;
			BoundFaction = context.LocalFaction;
			BoundMap = context.Match.GameMap;
			BoundTheme = context.Theme;
		}

		public void Dispose() { }
	}

	private sealed class ExtraFactionMod(string modId, FactionDef faction) : Mod
	{
		public override ModInfo ModInfo { get; } = new(modId, new Version(1, 0, 0));

		public override void InitMod(ModContext context)
		{
			context.AddContent(faction);
		}
	}

	[Fact]
	public void GameSceneAutoSelectsFactionHudAndThemeWithoutExplicitKey()
	{
		var faction = new FactionDef("themed")
		{
			Ui = new FactionUiDef
			{
				Theme = "base:northNineStar",
				Hud = "customHud",
			},
		};

		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				[ClientAssets.Namespace] = ClientAssets.Resources,
			},
			BuiltInMods = [new BaseMod(), new ExtraFactionMod("testfac", faction)],
			LoadModPackages = false,
			Language = "zh-CN",
			ConfigureResourcePipeline = (pipeline, files, assets, _) =>
			{
				TextureLoader.Register(pipeline, files, assets, _client.Assets);
				ThemeLoader.Register(pipeline, _client.Themes, assets);
			},
		});

		_client.Themes.ResolveInheritance();
		_client.Huds.RegisterHud("testfac:customHud", static _ => new CapturingHud());
		_client.AttachSession(session);

		using var match = MatchSession.Host(session.Content, "Tester", port: 0, local: true);
		Assert.True(WaitUntil(match, static m =>
		{
			m.Poll();
			return m.Client.PlayerId is not null && m.Client.Room.Players.Count == 1;
		}, TimeSpan.FromSeconds(5)));

		var playerId = match.Client.PlayerId!.Value;
		match.AssignFaction(playerId, "testfac:faction/themed");
		Assert.True(WaitUntil((match, playerId), static s =>
		{
			s.match.Poll();
			return s.match.Client.Room.Find(s.playerId)?.FactionId == "testfac:faction/themed";
		}, TimeSpan.FromSeconds(5)));

		var scene = new GameScene(_client, match);
		var manager = new SceneManager();
		scene.Enter(new SceneContext(_window, manager));

		Assert.Equal("testfac:customHud", scene.HudKey);
		var hud = Assert.IsType<CapturingHud>(scene.ActiveHud);
		Assert.True(_client.Themes.TryGet("base:northNineStar", out var expectedTheme));
		Assert.Same(expectedTheme, hud.BoundTheme);
		Assert.Equal("testfac:faction/themed", hud.BoundFaction?.FullId);

		scene.Exit();
	}

	[Fact]
	public void GameSceneWiresLocalPlayerDataMapAndFactionThemeAfterMatchStart()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				[ClientAssets.Namespace] = ClientAssets.Resources,
			},
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
			Language = "zh-CN",
			ConfigureResourcePipeline = (pipeline, files, assets, _) =>
			{
				TextureLoader.Register(pipeline, files, assets, _client.Assets);
				ThemeLoader.Register(pipeline, _client.Themes, assets);
			},
		});

		_client.Themes.ResolveInheritance();
		_client.Huds.RegisterHud(GameHudRegistry.DefaultKey, static _ => new CapturingHud());
		_client.AttachSession(session);

		using var match = MatchSession.Host(session.Content, "Tester", port: 0, local: true);
		Assert.True(WaitUntil(match, static m =>
		{
			m.Poll();
			return m.Client.PlayerId is not null && m.Client.Room.Players.Count == 1;
		}, TimeSpan.FromSeconds(5)));

		var playerId = match.Client.PlayerId!.Value;
		Assert.Equal("base:faction/nns", match.Client.Room.Find(playerId)?.FactionId);

		// Mimic SkirmishRoom.OnStart(): enter GameScene while Core/GameMap are still null.
		match.StartMatch(new Map(4, 4));
		var scene = new GameScene(_client, match);
		var manager = new SceneManager();
		scene.Enter(new SceneContext(_window, manager));

		Assert.Null(scene.LocalPlayer);
		Assert.Equal("base:faction/nns", scene.LocalFaction?.FullId);

		Assert.True(WaitUntil((match, scene), static s =>
		{
			s.scene.Update(new LogicTime(0, GameLoop.DefaultFixedStep, Fixed64.Zero), new TestInputState());
			return s.match.IsStarted && s.match.Core is not null && s.scene.LocalPlayer is not null;
		}, TimeSpan.FromSeconds(5)));

		Assert.NotNull(scene.LocalPlayer);
		Assert.Equal("base:faction/nns", scene.LocalPlayer.FactionId);
		Assert.Equal(0, scene.LocalPlayer.Team);
		Assert.Equal("base:faction/nns", scene.LocalFaction?.FullId);

		var rosterEntry = Assert.Single(scene.Players);
		Assert.Equal(playerId, rosterEntry.Id);
		Assert.Equal("Tester", rosterEntry.Name);
		Assert.Equal(0, rosterEntry.Team);
		Assert.False(rosterEntry.IsAi);
		Assert.Equal("base:faction/nns", rosterEntry.FactionId);
		Assert.Same(scene.LocalPlayer, rosterEntry.Data);

		var hud = Assert.IsType<CapturingHud>(scene.ActiveHud);
		Assert.True(_client.Themes.TryGet("base:northNineStar", out var expectedTheme));
		Assert.Same(expectedTheme, hud.BoundTheme);
		Assert.Same(scene.LocalPlayer, hud.BoundPlayer);
		Assert.Same(scene.LocalFaction, hud.BoundFaction);
		Assert.Same(match.GameMap, hud.BoundMap);

		scene.Exit();
	}

	[Fact]
	public void GameSceneLoadsPureXmlFactionHudAndThemeWithoutClientMod()
	{
		var modRes = new MemoryFileSystem();
		modRes.CreateDirectory("/Themes");
		modRes.WriteAllText("/Themes/xmlTheme.toml", """
			basePath = "/assets/client/Textures/Ui/normal"
			extends = "default"

			[colors]
			accent = "#33EE99"
			""");
		modRes.CreateDirectory("/UI");
		modRes.WriteAllText("/UI/xmlFactionHud.ui.xml", """
			<Ui>
				<Panel name="xmlFactionPanel" size="220,80" anchorMin="0,0" anchorMax="0,0">
					<Label name="xmlFactionLabel" text="Pure XML Faction" color="$accent" stretch="8,8" />
				</Panel>
			</Ui>
			""");

		var xmlFaction = new FactionDef("xmlOnly")
		{
			Ui = new FactionUiDef
			{
				Theme = "xmlTheme",
				HudXml = "UI/xmlFactionHud.ui.xml",
			},
		};

		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				[ClientAssets.Namespace] = ClientAssets.Resources,
				["xmlmod"] = modRes,
			},
			BuiltInMods = [new BaseMod(), new ExtraFactionMod("xmlmod", xmlFaction)],
			LoadModPackages = false,
			ConfigureResourcePipeline = (pipeline, files, assets, _) =>
			{
				TextureLoader.Register(pipeline, files, assets, _client.Assets);
				ThemeLoader.Register(pipeline, _client.Themes, assets);
			},
		});

		_client.Themes.ResolveInheritance();
		_client.AttachSession(session);

		using var match = MatchSession.Host(session.Content, "Tester", port: 0, local: true);
		WaitUntil(match, static m =>
		{
			m.Poll();
			return m.Client.PlayerId is not null && m.Client.Room.Players.Count == 1;
		}, TimeSpan.FromSeconds(5));

		match.AssignFaction(match.Client.PlayerId!.Value, "xmlmod:faction/xmlOnly");
		WaitUntil(match, static m =>
		{
			m.Poll();
			return m.Client.Room.Find(m.Client.PlayerId!.Value)?.FactionId == "xmlmod:faction/xmlOnly";
		}, TimeSpan.FromSeconds(5));

		var scene = new GameScene(_client, match);
		var manager = new SceneManager();
		scene.Enter(new SceneContext(_window, manager));

		Assert.Null(scene.HudKey);
		Assert.NotNull(scene.HudRoot.Find("xmlFactionPanel"));
		var label = Assert.IsType<UiLabel>(scene.HudRoot.Find("xmlFactionLabel"));
		Assert.Equal("Pure XML Faction", label.Text);
		Assert.Equal(new ColorF(0x33, 0xEE, 0x99, 255), label.TextColor);

		scene.Exit();
	}

	[Fact]
	public void SkirmishRoomFactionDropdownListsFactionsAndUpdatesRoomPlayer()
	{
		var secondFaction = new FactionDef("southernStar");

		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				[ClientAssets.Namespace] = ClientAssets.Resources,
			},
			BuiltInMods = [new BaseMod(), new ExtraFactionMod("extra", secondFaction)],
			LoadModPackages = false,
			Language = "zh-CN",
			ConfigureResourcePipeline = (pipeline, files, assets, _) =>
			{
				TextureLoader.Register(pipeline, files, assets, _client.Assets);
				ThemeLoader.Register(pipeline, _client.Themes, assets);
			},
		});

		_client.Themes.LoadFrom(ClientAssets.Resources);
		_client.Themes.ResolveInheritance();
		_client.AttachSession(session);

		var room = new SkirmishRoom(_client, new SessionContext(SessionType.Single, "Tester", "127.0.0.1", 0));
		var manager = new SceneManager();
		room.Enter(new SceneContext(_window, manager));

		var sessionField = typeof(SkirmishRoom).GetField("_session", BindingFlags.NonPublic | BindingFlags.Instance)!;
		var match = (MatchSession)sessionField.GetValue(room)!;
		var uiProperty = typeof(UiScene).GetProperty("Ui", BindingFlags.NonPublic | BindingFlags.Instance)!;
		var uiRoot = (UiRoot)uiProperty.GetValue(room)!;

		SpinWait.SpinUntil(() =>
		{
			room.Update(new LogicTime(0, GameLoop.DefaultFixedStep, Fixed64.Zero), new TestInputState());
			return match.Client.PlayerId is not null && match.Client.Room.Players.Count == 1;
		}, TimeSpan.FromSeconds(5));

		var playerId = match.Client.PlayerId!.Value;
		var dropdown = Assert.IsType<Dropdown>(uiRoot.Find($"factionDropdown_{playerId}"));
		Assert.Equal(2, dropdown.Items.Count);
		Assert.Equal("base:faction/nns", dropdown.SelectedValue);
		Assert.Equal("北九星联盟", dropdown.SelectedText);

		var targetIndex = -1;
		for (var i = 0; i < dropdown.Items.Count; i++)
		{
			if (Equals(dropdown.Items[i].Value, "extra:faction/southernStar"))
				targetIndex = i;
		}
		Assert.True(targetIndex >= 0);

		dropdown.SelectedIndex = targetIndex;
		SpinWait.SpinUntil(() =>
		{
			room.Update(new LogicTime(0, GameLoop.DefaultFixedStep, Fixed64.Zero), new TestInputState());
			return match.Client.Room.Find(playerId)?.FactionId == "extra:faction/southernStar";
		}, TimeSpan.FromSeconds(5));

		Assert.Equal("extra:faction/southernStar", match.Client.Room.Find(playerId)?.FactionId);
		room.Exit();
	}

	[Fact]
	public void SingleDllZipModCanProvideBothModAndClientMod()
	{
		var rootDir = Path.Combine(Path.GetTempPath(), "EdgeOfPlain.SingleDllModTests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(rootDir);

		try
		{
			var dataDir = Path.Combine(rootDir, "data");
			var modDir = Path.Combine(rootDir, "mods");
			Directory.CreateDirectory(dataDir);
			Directory.CreateDirectory(modDir);

			var dllPath = Path.Combine(rootDir, "CombinedMod.dll");
			EmitCombinedModAssembly(dllPath, "CombinedMod");

			var zipPath = Path.Combine(modDir, "combined.zip");
			using (var stream = File.Create(zipPath))
			using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
			{
				WriteZipEntry(archive, "mod.toml", Encoding.UTF8.GetBytes("""
					id = "combined"
					version = "1.0.0"
					"""));
				WriteZipEntry(archive, "CombinedMod.dll", File.ReadAllBytes(dllPath));
			}

			RunSingleDllModSession(dataDir, modDir);

			Directory.Delete(modDir, recursive: true);
			Assert.False(Directory.Exists(modDir));
		}
		finally
		{
			for (var i = 0; i < 15 && Directory.Exists(rootDir); i++)
			{
				try
				{
					Directory.Delete(rootDir, recursive: true);
					break;
				}
				catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
				{
					GC.Collect();
					GC.WaitForPendingFinalizers();
					GC.Collect();
				}
			}
		}
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	private static void RunSingleDllModSession(string dataDir, string modDir)
	{
		using var fonts = new UiFonts();
		var target = new FakeRenderTarget { Size = new Vector2u(800, 600) };
		var ui = new FakeUiSurface(new Vector2u(800, 600));
		using var client = new ClientContext(new FakeGameWindow(), fonts, target, ui);

		var session = EngineHost.Load(new EngineHostOptions
		{
			DataDirectory = dataDir,
			ModDirectory = modDir,
			PrimaryModId = null,
		});

		var clientMods = ClientModHost.Load(client, session);
		client.AttachSession(session, clientMods);

		Assert.Single(session.LoadedMods);
		Assert.Equal("combined", session.LoadedMods[0].ModInfo.Id);
		Assert.Single(clientMods.LoadedMods);
		Assert.Equal("combined", clientMods.LoadedMods[0].ModInfo.Id);
		Assert.Equal("CombinedMod.ClientEntry", clientMods.LoadedMods[0].GetType().FullName);
	}

	private static void EmitCombinedModAssembly(string path, string assemblyName)
	{
		var builder = new PersistedAssemblyBuilder(
			new AssemblyName(assemblyName),
			typeof(object).Assembly);
		var module = builder.DefineDynamicModule(assemblyName);

		var modType = module.DefineType(
			$"{assemblyName}.GameplayEntry",
			TypeAttributes.Public | TypeAttributes.Class,
			typeof(Mod));
		var modCtor = modType.DefineConstructor(
			MethodAttributes.Public,
			CallingConventions.Standard,
			Type.EmptyTypes);
		var modIl = modCtor.GetILGenerator();
		modIl.Emit(OpCodes.Ldarg_0);
		modIl.Emit(OpCodes.Call, typeof(Mod).GetConstructor(Type.EmptyTypes)!);
		modIl.Emit(OpCodes.Ret);
		modType.CreateType();

		var clientType = module.DefineType(
			$"{assemblyName}.ClientEntry",
			TypeAttributes.Public | TypeAttributes.Class,
			typeof(ClientMod));
		var clientCtor = clientType.DefineConstructor(
			MethodAttributes.Public,
			CallingConventions.Standard,
			Type.EmptyTypes);
		var clientIl = clientCtor.GetILGenerator();
		clientIl.Emit(OpCodes.Ldarg_0);
		clientIl.Emit(OpCodes.Call, typeof(ClientMod).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, Type.EmptyTypes)!);
		clientIl.Emit(OpCodes.Ret);
		clientType.CreateType();

		builder.Save(path);
	}

	private static void EmitClientModAssembly(string path, string assemblyName, string typeName)
	{
		var builder = new PersistedAssemblyBuilder(
			new AssemblyName(assemblyName),
			typeof(object).Assembly);
		var module = builder.DefineDynamicModule(assemblyName);
		var type = module.DefineType(
			typeName,
			TypeAttributes.Public | TypeAttributes.Class,
			typeof(ClientMod));

		var ctor = type.DefineConstructor(
			MethodAttributes.Public,
			CallingConventions.Standard,
			Type.EmptyTypes);
		var il = ctor.GetILGenerator();
		il.Emit(OpCodes.Ldarg_0);
		il.Emit(OpCodes.Call, typeof(ClientMod).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, Type.EmptyTypes)!);
		il.Emit(OpCodes.Ret);

		type.CreateType();
		builder.Save(path);
	}

	private static bool WaitUntil<TState>(TState state, Func<TState, bool> condition, TimeSpan timeout)
		=> SpinWait.SpinUntil(() => condition(state), timeout);

	private static void WriteZipEntry(ZipArchive archive, string name, byte[] bytes)
	{
		var entry = archive.CreateEntry(name);
		using var stream = entry.Open();
		stream.Write(bytes, 0, bytes.Length);
	}
}
