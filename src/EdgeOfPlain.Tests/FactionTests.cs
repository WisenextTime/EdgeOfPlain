using System;
using System.Linq;
using System.Threading.Tasks;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using EdgeOfPlain.Net;
using EdgeOfPlain.Net.Client;
using EdgeOfPlain.Net.Server;
using Xunit;
using Zio;

namespace EdgeOfPlain.Tests;

public sealed class FactionTests
{
	private sealed class ContentStubMod(string id, Action<ModContext> init) : Mod
	{
		public override ModInfo ModInfo { get; } = new(id, new Version(1, 0, 0));

		public override Type[]? RegisterTypes { get; protected set; } =
		[
			typeof(EntityDef),
			typeof(FactionDef),
		];

		public override void InitMod(ModContext context) => init(context);
	}

	private static EntityDef CreateEntity(string id) => new(id)
	{
		MaxHealth = 100,
		Texture = "Textures/Units/unit",
	};

	private static GameContent CreateContentWithFactions()
	{
		var content = GameContent.CreateDefault();
		content.Schema.RegisterType<EntityDef>();
		content.Schema.RegisterType<FactionDef>();
		content.Schema.Refresh();

		var modA = new ContentStubMod("base", ctx =>
		{
			ctx.AddContent(CreateEntity("hq"));
			ctx.AddContent(CreateEntity("builder"));
			ctx.AddContent(CreateEntity("rifle"));
			ctx.AddContent(CreateEntity("tank"));
			ctx.AddContent(new FactionDef("alpha")
			{
				Flag = "Textures/Ui/alpha#flag",
				BaseUnit = "hq",
				BuilderUnit = "builder",
				LowTierUnit = "rifle",
				HighTierUnit = "tank",
				Ui = new FactionUiDef
				{
					Theme = "alphaTheme",
					Hud = "alphaHud",
				},
			});
		});
		var modB = new ContentStubMod("exp", ctx =>
		{
			ctx.AddContent(new FactionDef("beta")
			{
				LowTierUnit = "base:entity/rifle",
				Ui = new FactionUiDef
				{
					Theme = "base:alphaTheme",
					Hud = "default",
					HudXml = "UI/betaHud.ui.xml",
				},
			});
		});

		using (var ctxA = new ModContext(modA, content)) modA.InitMod(ctxA);
		using (var ctxB = new ModContext(modB, content)) modB.InitMod(ctxB);

		return content;
	}

	[Fact]
	public void FactionDefDeserializesFromJsonAndResolvesKeysAndPaths()
	{
		var content = GameContent.CreateDefault();
		content.Schema.RegisterType<FactionDef>();
		content.Schema.Refresh();

		const string json = """
			{
				"type": "faction",
				"id": "nomad",
				"flag": "Textures/Ui/nomad#crest",
				"baseUnit": "hq",
				"lowTierUnit": "base:entity/scout",
				"ui": {
					"theme": "nomad",
					"hud": "nomadHud",
					"hudXml": "UI/nomadHud.ui.xml"
				}
			}
			""";

		var faction = ContentSerializer.Deserialize<FactionDef>(json, content.Schema);
		Assert.NotNull(faction);
		var mod = new ContentStubMod("myMod", ctx => ctx.AddContent(faction));
		using (var ctx = new ModContext(mod, content)) mod.InitMod(ctx);

		Assert.Equal("nomad", faction.Id);
		Assert.Equal("myMod:faction/nomad", faction.FullId);
		Assert.Equal("myMod-faction-nomad", faction.LocalizationKey);
		Assert.Equal(new UPath("/assets/myMod/Textures/Ui/nomad#crest"), faction.ResolveFlagPath());
		Assert.Equal("myMod:nomad", faction.ResolveThemeKey());
		Assert.Equal("myMod:nomadHud", faction.ResolveHudKey());
		Assert.Equal(new UPath("/assets/myMod/UI/nomadHud.ui.xml"), faction.ResolveHudXmlPath());
		Assert.Equal("hq", faction.BaseUnit);
		Assert.Null(faction.BuilderUnit);
		Assert.Equal("base:entity/scout", faction.LowTierUnit);
		Assert.Null(faction.HighTierUnit);
	}

	[Fact]
	public void FactionKeysKeepExplicitNamespaceAndDefaultKeyword()
	{
		var content = CreateContentWithFactions();
		var alpha = content.Store.Resolve<FactionDef>("base:faction/alpha");
		var beta = content.Store.Resolve<FactionDef>("exp:faction/beta");

		Assert.Equal("base:alphaTheme", alpha.ResolveThemeKey());
		Assert.Equal("base:alphaHud", alpha.ResolveHudKey());
		Assert.Null(alpha.ResolveHudXmlPath());

		Assert.Equal("base:alphaTheme", beta.ResolveThemeKey());
		Assert.Equal("default", beta.ResolveHudKey());
		Assert.Equal(new UPath("/assets/exp/UI/betaHud.ui.xml"), beta.ResolveHudXmlPath());

		content.Seal();
		Assert.Equal("base:entity/hq", alpha.ResolveBaseUnit(content.Store)?.FullId);
		Assert.Equal("base:entity/builder", alpha.ResolveBuilderUnit(content.Store)?.FullId);
		Assert.Equal("base:entity/rifle", alpha.ResolveLowTierUnit(content.Store)?.FullId);
		Assert.Equal("base:entity/tank", alpha.ResolveHighTierUnit(content.Store)?.FullId);
		Assert.Null(beta.ResolveBaseUnit(content.Store));
		Assert.Null(beta.ResolveBuilderUnit(content.Store));
		Assert.Equal("base:entity/rifle", beta.ResolveLowTierUnit(content.Store)?.FullId);
		Assert.Null(beta.ResolveHighTierUnit(content.Store));
	}

	[Theory]
	[InlineData("base")]
	[InlineData("builder")]
	[InlineData("low")]
	[InlineData("high")]
	public void SealThrowsWhenAnyFactionUnitSlotIsMissing(string slot)
	{
		var content = GameContent.CreateDefault();
		content.Schema.RegisterType<EntityDef>();
		content.Schema.RegisterType<FactionDef>();
		content.Schema.Refresh();

		var faction = new FactionDef("broken")
		{
			BaseUnit = slot == "base" ? "missing-base" : null,
			BuilderUnit = slot == "builder" ? "missing-builder" : null,
			LowTierUnit = slot == "low" ? "missing-low" : null,
			HighTierUnit = slot == "high" ? "missing-high" : null,
		};
		var mod = new ContentStubMod("base", ctx => ctx.AddContent(faction));
		using (var ctx = new ModContext(mod, content)) mod.InitMod(ctx);

		var ex = Assert.Throws<ContentResolutionException>(content.Seal);
		Assert.Contains("broken", ex.Message);
		Assert.False(content.IsSealed);
		Assert.False(content.Store.IsSealed);
	}

	[Theory]
	[InlineData("zh-CN", "北九星联盟")]
	[InlineData("en", "Northern Nine-Star League")]
	public void BaseModLoadsNorthNineStarFactionDefinition(string language, string expectedName)
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
			Language = language,
		});

		var faction = session.Content.Store.Get<FactionDef>("base:faction/nns");
		Assert.NotNull(faction);
		Assert.Equal("base:faction/nns", faction.FullId);
		Assert.Equal("base-faction-nns", faction.LocalizationKey);
		Assert.Equal(expectedName, session.Content.Localization.GetMessage($"{faction.LocalizationKey}-name"));
		Assert.Equal(new UPath("/assets/base/Textures/Ui/northNineStar#nineStarCrest"), faction.ResolveFlagPath());
		Assert.Equal("base:northNineStar", faction.ResolveThemeKey());
		Assert.Null(faction.ResolveHudKey());
		Assert.Equal("base:entity/nns-mobileBase", faction.ResolveBaseUnit(session.Content.Store)?.FullId);
		Assert.Null(faction.ResolveBuilderUnit(session.Content.Store));
		Assert.Equal("base:entity/nns-baseInfantry", faction.ResolveLowTierUnit(session.Content.Store)?.FullId);
		Assert.Null(faction.ResolveHighTierUnit(session.Content.Store));
	}

	[Fact]
	public async Task LobbyFactionSelectionSyncsOverNetworkAndRoundTripsInSnapshot()
	{
		var content = CreateContentWithFactions();
		content.Seal();
		const string checksum = "faction-net-tests";

		using var server = new ServerNetNode(content, 0, 4, checksum);
		using var host = new ClientNetNode(content, "127.0.0.1", server.LocalPort, checksum, "Host");
		NetworkTestSession.PumpUntil(host, static h => h.PlayerId is not null && h.Room.Players.Count == 1, server, host);

		using var guest = new ClientNetNode(content, "127.0.0.1", server.LocalPort, checksum, "Guest");
		NetworkTestSession.PumpUntil((host, guest),
			static s => s.guest.PlayerId is not null && s.host.Room.Players.Count == 2 && s.guest.Room.Players.Count == 2,
			server, host, guest);

		// Default faction is the first registered faction ordered by FullId.
		var expectedDefault = content.Store.All<FactionDef>()
			.OrderBy(static f => f.FullId, StringComparer.Ordinal)
			.First().FullId;
		Assert.Equal(expectedDefault, host.Room.Find(host.PlayerId!.Value)?.FactionId);
		Assert.Equal(expectedDefault, guest.Room.Find(guest.PlayerId!.Value)?.FactionId);

		// Host adds an AI player; AI also starts with default faction.
		host.RequestAddAi("Bot");
		NetworkTestSession.PumpUntil((host, guest),
			static s => s.host.Room.Players.Count == 3 && s.guest.Room.Players.Count == 3,
			server, host, guest);
		var aiPlayer = Assert.Single(host.Room.Players, static p => p.Kind == RoomPlayerKind.Ai);
		Assert.Equal(expectedDefault, aiPlayer.FactionId);

		// Guest assigns their own faction.
		guest.RequestAssignFaction(guest.PlayerId!.Value, "exp:faction/beta");
		NetworkTestSession.PumpUntil((host, guest), static s =>
			s.host.Room.Find(s.guest.PlayerId!.Value)?.FactionId == "exp:faction/beta" &&
			s.guest.Room.Find(s.guest.PlayerId!.Value)?.FactionId == "exp:faction/beta",
			server, host, guest);

		// Host (admin) assigns AI faction.
		host.RequestAssignFaction(aiPlayer.Id, "exp:faction/beta");
		NetworkTestSession.PumpUntil((host, aiId: aiPlayer.Id), static s =>
			s.host.Room.Find(s.aiId)?.FactionId == "exp:faction/beta",
			server, host, guest);

		// Non-admin client cannot assign another player's faction (throws locally and ignored server-side).
		Assert.Throws<InvalidOperationException>(() =>
			guest.RequestAssignFaction(host.PlayerId!.Value, "exp:faction/beta"));
		Assert.Throws<ArgumentException>(() =>
			host.RequestAssignFaction(host.PlayerId!.Value, "exp:faction/nonexistent"));

		// Invalid raw packet from guest targeting host is ignored by server.
		NetworkTestSession.PumpFor(TimeSpan.FromMilliseconds(20), server, host, guest);
		Assert.Equal(expectedDefault, host.Room.Find(host.PlayerId!.Value)?.FactionId);

		// Start match and confirm GameCore.Players receives synced factions.
		server.StartMatch(new Map(2, 2));
		NetworkTestSession.PumpUntil((host, guest),
			static s => s.host.PendingMap is not null && s.host.PendingWorldSeed is not null &&
			            s.guest.PendingMap is not null && s.guest.PendingWorldSeed is not null,
			server, host, guest);

		using var hostCore = new GameCore(content);
		using var guestCore = new GameCore(content);
		var hostWorld = hostCore.CreateWorld(WorldKey.Primary, GameMap.Build(host.PendingMap!.Value, content),
			host.PendingWorldSeed!.Value);
		var guestWorld = guestCore.CreateWorld(WorldKey.Primary, GameMap.Build(guest.PendingMap!.Value, content),
			guest.PendingWorldSeed!.Value);
		host.BindGameCore(hostCore, NetworkTestSession.Delta);
		guest.BindGameCore(guestCore, NetworkTestSession.Delta);
		host.MarkWorldReady(hostWorld);
		guest.MarkWorldReady(guestWorld);
		NetworkTestSession.PumpUntil((host, guest),
			static s => s.host.IsStarted && s.guest.IsStarted,
			server, host, guest);

		Assert.Equal(expectedDefault, hostCore.GetPlayerFaction(host.PlayerId!.Value));
		Assert.Equal("exp:faction/beta", hostCore.GetPlayerFaction(guest.PlayerId!.Value));
		Assert.Equal("exp:faction/beta", hostCore.GetPlayerFaction(aiPlayer.Id));
		Assert.Equal("exp:faction/beta", guestCore.GetPlayerFaction(guest.PlayerId!.Value));

		// Snapshot round-trip preserves player FactionId.
		hostCore.Pause();
		var snapshotBytes = await GameSnapshot.CaptureAsync(hostCore, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(snapshotBytes, content, TestContext.Current.CancellationToken);
		using var restoredCore = new GameCore(content);
		restoredCore.Pause();
		snapshot.Apply(restoredCore);

		Assert.Equal(expectedDefault, restoredCore.GetPlayerFaction(host.PlayerId!.Value));
		Assert.Equal("exp:faction/beta", restoredCore.GetPlayerFaction(guest.PlayerId!.Value));
		Assert.Equal("exp:faction/beta", restoredCore.GetPlayerFaction(aiPlayer.Id));
	}
}
