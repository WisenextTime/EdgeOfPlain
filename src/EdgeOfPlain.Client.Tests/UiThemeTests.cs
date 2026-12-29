using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using Tomlyn;
using Xunit;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Client.Tests;

public sealed class UiThemeTests
{
	private sealed class DummyMod(string id) : Mod
	{
		public override ModInfo ModInfo { get; } = new(id, new Version(1, 0, 0));
	}

	[Fact]
	public void LookupTableDeserializesCustomEntriesCaseInsensitively()
	{
		const string toml = """
			basePath = "/assets/mymod/Textures/Ui"

			[textures]
			customFrame = "#frame"
			panel = "#customPanel"

			[colors]
			accent = "#3CD3FF"

			[nineSlices]
			customFrame = [0, 0, 48, 48, 8, 8, 8, 8, 1]

			[numbers]
			borderWidth = 3.5

			[strings]
			factionLabel = "Terran Command"
			""";

		var theme = TomlSerializer.Deserialize<UiTheme>(toml, SchemaRegistry.DefaultOptions)!;

		Assert.True(theme.TryGetTexture("CUSTOMFRAME", out var tex));
		Assert.Equal(new UPath("/assets/mymod/Textures/Ui#frame"), tex);
		Assert.True(theme.TryGetSprite("customframe", out var spriteTex, out var spriteSlice));
		Assert.Equal(tex, spriteTex);
		Assert.Equal(new NineSlice(new Rectangle(0, 0, 48, 48), 8, 8, 8, 8, NineSliceMode.Tile), spriteSlice);
		Assert.Equal(new ColorF(0x3C, 0xD3, 0xFF, 255), theme.GetColor("ACCENT"));
		Assert.Equal(3.5f, theme.GetNumber("BORDERWIDTH"));
		Assert.Equal("Terran Command", theme.GetString("FACTIONLABEL"));
	}

	[Fact]
	public void InheritanceResolvesTexturesAgainstDefiningThemeBasePathAndSupportsClear()
	{
		var rootTheme = new UiTheme { BasePath = "/assets/client/Textures/Ui/normal" }
			.SetTexture(UiThemeKeys.Textures.Panel, "#panelBox")
			.SetTexture(UiThemeKeys.Textures.ButtonNormal, "#button")
			.SetTexture("cleared", "#old")
			.SetColor("accent", ColorF.Cyan)
			.SetNineSlice(UiThemeKeys.NineSlices.Panel, new NineSlice(new Rectangle(0, 0, 64, 64), 16, 16, 16, 16));

		var childTheme = new UiTheme { BasePath = "/assets/faction/Textures/hud", Extends = "default" }
			.SetTexture(UiThemeKeys.Textures.Panel, "#factionPanel")
			.SetTexture("cleared", string.Empty)
			.SetNumber("padding", 12f);

		var grandChildTheme = new UiTheme { BasePath = "/assets/elite/Textures/hud", Extends = "faction" }
			.SetColor("accent", ColorF.Red);

		var registry = new UiThemeRegistry();
		registry.Add("default", rootTheme);
		registry.Add("faction", childTheme);
		registry.Add("elite", grandChildTheme);
		registry.ResolveInheritance();

		// Inherited from grandparent uses grandparent's BasePath
		Assert.Equal(
			new UPath("/assets/client/Textures/Ui/normal#button"),
			grandChildTheme.GetTexture(UiThemeKeys.Textures.ButtonNormal));

		// Overridden by parent uses parent's BasePath
		Assert.Equal(
			new UPath("/assets/faction/Textures/hud#factionPanel"),
			grandChildTheme.GetTexture(UiThemeKeys.Textures.Panel));

		// Explicitly cleared texture in parent stops inheritance chain
		Assert.False(grandChildTheme.TryGetTexture("cleared", out var cleared));
		Assert.Equal(UPath.Empty, cleared);

		// Color overridden in grandchild, nine-slice inherited from grandparent, number from parent
		Assert.Equal(ColorF.Red, grandChildTheme.GetColor("accent"));
		Assert.Equal(
			new NineSlice(new Rectangle(0, 0, 64, 64), 16, 16, 16, 16),
			grandChildTheme.GetNineSlice(UiThemeKeys.NineSlices.Panel));
		Assert.Equal(12f, grandChildTheme.GetNumber("padding"));
	}

	[Fact]
	public void CyclicInheritanceDoesNotLoopOrThrow()
	{
		var registry = new UiThemeRegistry();
		var a = new UiTheme { Extends = "b" }.SetColor("onlyA", ColorF.Green);
		var b = new UiTheme { Extends = "a" }.SetColor("onlyB", ColorF.Blue);
		registry.Add("a", a);
		registry.Add("b", b);

		registry.ResolveInheritance();

		Assert.False(a.TryGetColor("onlyB", out _) && b.TryGetColor("onlyA", out _));
		Assert.Equal(ColorF.Green, a.GetColor("onlyA"));
		Assert.Equal(ColorF.Blue, b.GetColor("onlyB"));
	}

	[Fact]
	public void ThemeLoaderLoadsAcrossNamespacesAndResolvesInheritance()
	{
		var clientFs = new MemoryFileSystem();
		clientFs.CreateDirectory("/Themes");
		clientFs.WriteAllText("/Themes/default.toml", """
			basePath = "/assets/client/Textures/Ui/normal"

			[textures]
			panel = "#panelBox"
			buttonNormal = "#button"

			[colors]
			accent = "#FFFFFF"
			""");

		var modFs = new MemoryFileSystem();
		modFs.CreateDirectory("/Themes");
		modFs.WriteAllText("/Themes/terran.toml", """
			basePath = "/assets/terran/Textures/ui"
			extends = "default"

			[textures]
			customOrb = "#orb"

			[colors]
			accent = "#3CD3FF"
			""");

		var themes = new UiThemeRegistry();
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = modFs,
			BaseNamespace = "terran",
			PrimaryModId = "terran",
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				[ClientAssets.Namespace] = clientFs,
			},
			BuiltInMods = [new DummyMod("terran")],
			LoadModPackages = false,
			ConfigureResourcePipeline = (pipeline, _, assets, _) =>
				ThemeLoader.Register(pipeline, themes, assets),
		});

		themes.ResolveInheritance();

		Assert.True(themes.TryGetDefault(out var defaultTheme));
		Assert.True(themes.TryGet("terran:terran", out var qualified));
		Assert.True(themes.TryGet("terran", out var shortName));
		Assert.Same(qualified, shortName);
		Assert.Same(defaultTheme, qualified.Parent);
		Assert.Equal(new UPath("/assets/terran/Textures/ui#orb"), qualified.GetTexture("customOrb"));
		Assert.Equal(
			new UPath("/assets/client/Textures/Ui/normal#panelBox"),
			qualified.GetTexture(UiThemeKeys.Textures.Panel));
		Assert.Equal(new ColorF(0x3C, 0xD3, 0xFF, 255), qualified.GetColor("accent"));
	}

	[Fact]
	public void XmlResolvesDollarThemeReferencesAndLoadsIntoChildContainer()
	{
		var slice = new NineSlice(new Rectangle(0, 0, 32, 32), 6, 6, 6, 6);
		var themes = new UiThemeRegistry();
		var custom = new UiTheme { BasePath = "/assets/faction/Textures/ui" }
			.SetTexture(UiThemeKeys.Textures.Panel, "#panel")
			.SetTexture("crest", "#crest")
			.SetNineSlice("crestSlice", slice)
			.SetColor("hudAccent", new ColorF(0xFF, 0xAA, 0x00, 255))
			.SetNumber("titleSpacing", 2.5f)
			.SetString("hudTitle", "Dominion HUD");
		themes.Add("default", custom);

		var loader = new UiXmlLoader(themes);
		const string xml = """
			<Ui theme="default">
				<Panel name="rootPanel" stretch="0" texture="$crest" nineSlice="$crestSlice" tint="$hudAccent">
					<Label name="title" text="$theme:hudTitle" color="$hudAccent" lineSpacing="$titleSpacing" />
					<Label name="price" text="$100" color="White" />
				</Panel>
			</Ui>
			""";

		var root = new UiRoot();
		var sibling = new UiElement { Name = "sibling" };
		var target = new UiElement { Name = "target" };
		target.SetStretch(Vector2.Zero);
		root.Add(sibling, target);

		loader.LoadInto(target, xml);
		root.Resize(new Vector2(800, 600));

		Assert.NotNull(root.Find("sibling"));
		var panel = Assert.IsType<Panel>(target.Find("rootPanel"));
		Assert.Equal(new UPath("/assets/faction/Textures/ui#crest"), panel.Texture);
		Assert.Equal(slice, panel.NineSlice);
		Assert.Equal(new ColorF(0xFF, 0xAA, 0x00, 255), panel.Tint);

		var title = Assert.IsType<Label>(target.Find("title"));
		Assert.Equal("Dominion HUD", title.Text);
		Assert.Equal(new ColorF(0xFF, 0xAA, 0x00, 255), title.TextColor);
		Assert.Equal(2.5f, title.LineSpacing);

		Assert.Equal("$100", target.Find<Label>("price")!.Text);
	}

	[Fact]
	public void BaseExampleThemeLoadsInheritsDefaultAndRegistersAtlasSprites()
	{
		using var catalog = new ClientAssetCatalog();
		var themes = new UiThemeRegistry();

		using var session = LoadBaseExampleSession(catalog, themes);

		themes.ResolveInheritance();

		Assert.True(themes.TryGetDefault(out var defaultTheme));
		Assert.True(themes.TryGet("base:example", out var example));
		Assert.True(themes.TryGet("example", out var shortExample));
		Assert.Same(example, shortExample);
		Assert.Same(defaultTheme, example.Parent);

		// Overridden and custom textures point to base example atlas and exist in catalog.
		string[] exampleKeys =
		[
			UiThemeKeys.Textures.Panel,
			UiThemeKeys.Textures.ButtonNormal,
			UiThemeKeys.Textures.Selection,
			"factionBadge",
			"commandSlot",
		];
		foreach (var key in exampleKeys)
		{
			Assert.True(example.TryGetTexture(key, out var path), $"Missing texture key '{key}'.");
			Assert.StartsWith("/assets/base/Textures/Ui/example#", path.FullName, StringComparison.Ordinal);
			Assert.True(catalog.TryGet<TextureData>(path, out _), $"Sprite '{path}' was not registered by TextureLoader.");
		}

		// Inherited textures fall back to client default atlas.
		Assert.Equal(
			new UPath("/assets/client/Textures/Ui/normal#checkbox"),
			example.GetTexture(UiThemeKeys.Textures.Checkbox));
		Assert.Equal(
			new UPath("/assets/client/Textures/Ui/normal#switch"),
			example.GetTexture(UiThemeKeys.Textures.Switch));
		Assert.Equal(
			new UPath("/assets/client/Textures/Ui/normal#arrowDown"),
			example.GetTexture(UiThemeKeys.Textures.ArrowDown));

		// Custom values resolve through both theme API and XML markup.
		Assert.Equal(new ColorF(0xF4, 0xB8, 0x52, 255), example.GetColor("accent"));
		Assert.Equal(12f, example.GetNumber("hudPadding"));
		Assert.Equal("Example Faction Theme", example.GetString("displayName"));

		var assetReader = session.Assets;
		var localization = session.Content.Localization;
		var icons = session.Content.Icons;
		var loader = new UiXmlLoader(themes, () => assetReader, () => localization, () => icons);
		var root = loader.LoadFromXml("""
			<Ui theme="base:example">
				<Panel name="badge" texture="$factionBadge" nineSlice="$factionBadge" size="64,64">
					<Label name="title" text="$theme:displayName" color="$accent" />
				</Panel>
			</Ui>
			""");

		var badge = Assert.IsType<Panel>(root.Find("badge"));
		Assert.Equal(new UPath("/assets/base/Textures/Ui/example#factionBadge"), badge.Texture);
		Assert.Equal(new NineSlice(new Rectangle(0, 0, 64, 64), 8, 8, 8, 8), badge.NineSlice);

		var title = Assert.IsType<Label>(root.Find("title"));
		Assert.Equal("Example Faction Theme", title.Text);
		Assert.Equal(new ColorF(0xF4, 0xB8, 0x52, 255), title.TextColor);
	}

	[Theory]
	[InlineData("zh-CN", "北九星联盟", "碎星重聚 · 寒原行营")]
	[InlineData("en", "Northern Nine-Star League", "Shattered Stars Reunited · Steppe Command")]
	public void NorthNineStarThemeLoadsAllSpritesCustomVariantsAndLocalizedStrings(
		string language,
		string expectedName,
		string expectedMotto)
	{
		using var catalog = new ClientAssetCatalog();
		var themes = new UiThemeRegistry();

		using var session = LoadBaseExampleSession(catalog, themes, language);

		themes.ResolveInheritance();

		Assert.True(themes.TryGet("base:northNineStar", out var theme));
		Assert.True(themes.TryGet("northNineStar", out var shortTheme));
		Assert.Same(theme, shortTheme);
		Assert.Same(themes.Default, theme.Parent);

		// Verify EVERY declared texture key resolves to northNineStar atlas and exists in ClientAssetCatalog.
		Assert.True(theme.Textures.Count >= 40);
		foreach (var key in theme.Textures.Keys)
		{
			Assert.True(theme.TryGetTexture(key, out var path), $"Missing texture key '{key}'.");
			Assert.StartsWith("/assets/base/Textures/Ui/northNineStar#", path.FullName, StringComparison.Ordinal);
			Assert.True(catalog.TryGet<TextureData>(path, out _), $"Sprite '{path}' was not registered by TextureLoader.");
		}

		// Verify custom modular panels, tiled weathered nine-slices, semantic colors, and all 9 clan star colors.
		Assert.Equal(NineSliceMode.Tile, theme.GetNineSlice("panel")?.Mode);
		Assert.Equal(NineSliceMode.Tile, theme.GetNineSlice("button")?.Mode);
		Assert.Equal(NineSliceMode.Tile, theme.GetNineSlice("panelCaravan")?.Mode);
		Assert.Equal(NineSliceMode.Tile, theme.GetNineSlice("panelWarBanner")?.Mode);
		Assert.Equal(NineSliceMode.Tile, theme.GetNineSlice("panelTelemetry")?.Mode);
		Assert.Equal(NineSliceMode.Tile, theme.GetNineSlice("bannerRibbon")?.Mode);
		Assert.True(theme.TryGetColor("rust", out _), "Missing weathering color 'rust'.");
		Assert.True(theme.TryGetColor("patina", out _), "Missing weathering color 'patina'.");
		for (var i = 1; i <= 9; i++)
			Assert.True(theme.TryGetColor($"star{i}", out _), $"Missing clan color 'star{i}'.");
		Assert.Equal(9f, theme.GetNumber("starCount"));

		// Verify $theme: strings resolve through Fluent localization.
		var assetReader = session.Assets;
		var localization = session.Content.Localization;
		var icons = session.Content.Icons;
		var loader = new UiXmlLoader(themes, () => assetReader, () => localization, () => icons);
		var root = loader.LoadFromXml("""
			<Ui theme="base:northNineStar">
				<Panel name="crest" texture="$nineStarCrest" size="64,64">
					<Label name="name" text="$theme:displayName" color="$accent" />
					<Label name="motto" text="$theme:motto" color="$textMuted" />
				</Panel>
			</Ui>
			""");

		Assert.Equal(expectedName, root.Find<Label>("name")!.Text);
		Assert.Equal(expectedMotto, root.Find<Label>("motto")!.Text);
	}

	private static EngineSession LoadBaseExampleSession(
		ClientAssetCatalog catalog,
		UiThemeRegistry themes,
		string? language = null)
		=> EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				[ClientAssets.Namespace] = ClientAssets.Resources,
			},
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
			Language = language,
			ConfigureResourcePipeline = (pipeline, files, assets, _) =>
			{
				TextureLoader.Register(pipeline, files, assets, catalog);
				ThemeLoader.Register(pipeline, themes, assets);
			},
		});
}
