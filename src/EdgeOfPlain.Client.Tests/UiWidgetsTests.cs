using System;
using System.Drawing;
using System.IO;
using System.Numerics;
using System.Reflection;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.Api.UI.Layouts;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using Tomlyn;
using Xunit;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Client.Tests;

public sealed class UiWidgetsTests
{
	private sealed class DummyMod : Mod
	{
		public override ModInfo ModInfo { get; } = new("base", new Version(1, 0, 0));
	}

	private static UiTheme CreateTheme() => new UiTheme
	{
		BasePath = "/assets/client/Textures/Ui/normal",
	}
		.SetTexture(UiThemeKeys.Textures.Panel, "#panelBox")
		.SetNineSlice(UiThemeKeys.NineSlices.Panel, new NineSlice(new Rectangle(0, 0, 64, 64), 16, 16, 16, 16))
		.SetTexture(UiThemeKeys.Textures.ButtonNormal, "#button")
		.SetTexture(UiThemeKeys.Textures.ButtonHover, "#buttonHover")
		.SetTexture(UiThemeKeys.Textures.ButtonPressed, "#buttonPressed")
		.SetTexture(UiThemeKeys.Textures.ButtonDisable, "#buttonDisable")
		.SetNineSlice(UiThemeKeys.NineSlices.Button, new NineSlice(new Rectangle(0, 0, 64, 64), 16, 16, 16, 16))
		.SetTexture(UiThemeKeys.Textures.Checkbox, "#checkbox")
		.SetTexture(UiThemeKeys.Textures.CheckboxHover, "#checkboxHover")
		.SetTexture(UiThemeKeys.Textures.CheckboxPressed, "#checkboxPressed")
		.SetTexture(UiThemeKeys.Textures.CheckboxDisabled, "#checkboxDisabled")
		.SetTexture(UiThemeKeys.Textures.CheckboxPressedHover, "#checkboxPressedHover")
		.SetTexture(UiThemeKeys.Textures.CheckboxPressedDisable, "#checkboxPressedDisable")
		.SetTexture(UiThemeKeys.Textures.Switch, "#switch")
		.SetTexture(UiThemeKeys.Textures.SwitchHover, "#switchHover")
		.SetTexture(UiThemeKeys.Textures.SwitchPressed, "#switchPressed")
		.SetTexture(UiThemeKeys.Textures.SwitchDisabled, "#switchDisabled")
		.SetTexture(UiThemeKeys.Textures.SwitchPressedHover, "#switchPressedHover")
		.SetTexture(UiThemeKeys.Textures.SwitchPressedDisable, "#switchPressedDisable")
		.SetTexture(UiThemeKeys.Textures.ScrollBackground, "#scrollBackground")
		.SetNineSlice(UiThemeKeys.NineSlices.ScrollBox, new NineSlice(new Rectangle(0, 0, 16, 32), 4, 4, 4, 4))
		.SetTexture(UiThemeKeys.Textures.ScrollKnob, "#scrollKnob")
		.SetNineSlice(UiThemeKeys.NineSlices.ScrollKnob, new NineSlice(new Rectangle(0, 0, 16, 32), 4, 10, 4, 10))
		.SetTexture(UiThemeKeys.Textures.Selection, "#selection")
		.SetNineSlice(UiThemeKeys.NineSlices.Selection, new NineSlice(new Rectangle(0, 0, 32, 31), 10, 10, 10, 10));

	private static UPath? ResolveToggleTexture(UiToggleBase toggle)
		=> (UPath?)typeof(UiToggleBase)
			.GetMethod("ResolveTexture", BindingFlags.NonPublic | BindingFlags.Instance)!
			.Invoke(toggle, null);

	private static string FindRepoRoot()
	{
		var dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null)
		{
			if (File.Exists(Path.Combine(dir.FullName, "res", "client", "UI", "skirmishRoom.ui.xml")))
				return dir.FullName;
			dir = dir.Parent;
		}

		throw new DirectoryNotFoundException("Could not locate repository root from test base directory.");
	}

	[Fact]
	public void SwitchAndCheckboxResolveAllSixStatesAndToggle()
	{
		var theme = CreateTheme();
		var sw = new Switch(theme);
		var cb = new Checkbox(theme);

		Assert.Equal(new Vector2(38f, 24f), sw.OffsetMax - sw.OffsetMin);
		Assert.Equal(new Vector2(24f, 24f), cb.OffsetMax - cb.OffsetMin);

		sw.SetAnchored(Vector2.Zero, new Vector2(10f, 10f), Switch.DefaultSize);
		var root = new UiRoot();
		root.Add(sw);
		root.Resize(new Vector2(400f, 300f));
		Assert.Equal(new Vector2(38f, 24f), sw.Size);

		var changedCount = 0;
		var lastValue = false;
		sw.CheckedChanged += (_, val) =>
		{
			changedCount++;
			lastValue = val;
		};

		// Unchecked normal
		Assert.Equal("/assets/client/Textures/Ui/normal#switch", ResolveToggleTexture(sw)?.FullName);

		// Unchecked hover
		root.UpdatePointer(new PointerInput(new Vector2(20f, 20f), false, false, false));
		Assert.Equal("/assets/client/Textures/Ui/normal#switchHover", ResolveToggleTexture(sw)?.FullName);

		// Click to check
		root.UpdatePointer(new PointerInput(new Vector2(20f, 20f), true, true, false));
		root.UpdatePointer(new PointerInput(new Vector2(20f, 20f), false, false, true));
		Assert.True(sw.IsChecked);
		Assert.Equal(1, changedCount);
		Assert.True(lastValue);
		Assert.Equal("/assets/client/Textures/Ui/normal#switchPressedHover", ResolveToggleTexture(sw)?.FullName);

		// Checked normal
		root.UpdatePointer(new PointerInput(new Vector2(300f, 200f), false, false, false));
		Assert.Equal("/assets/client/Textures/Ui/normal#switchPressed", ResolveToggleTexture(sw)?.FullName);

		// Checked disabled ignores clicks
		sw.Enabled = false;
		Assert.Equal("/assets/client/Textures/Ui/normal#switchPressedDisable", ResolveToggleTexture(sw)?.FullName);
		root.UpdatePointer(new PointerInput(new Vector2(20f, 20f), true, true, false));
		root.UpdatePointer(new PointerInput(new Vector2(20f, 20f), false, false, true));
		Assert.True(sw.IsChecked);
		Assert.Equal(1, changedCount);

		// Silent reset doesn't fire event
		sw.SetCheckedSilent(false);
		Assert.False(sw.IsChecked);
		Assert.Equal(1, changedCount);
		Assert.Equal("/assets/client/Textures/Ui/normal#switchDisabled", ResolveToggleTexture(sw)?.FullName);

		// Checkbox states match theme
		Assert.Equal("/assets/client/Textures/Ui/normal#checkbox", ResolveToggleTexture(cb)?.FullName);
		cb.SetCheckedSilent(true);
		Assert.Equal("/assets/client/Textures/Ui/normal#checkboxPressed", ResolveToggleTexture(cb)?.FullName);
	}

	[Fact]
	public void ScrollViewScrollsByWheelDragsThumbAndClipsHiddenChildren()
	{
		var scroll = new ScrollView(CreateTheme())
		{
			ScrollStep = 50f,
			ScrollbarWidth = 16f,
			ScrollbarSpacing = 6f,
		};
		scroll.SetPadding(8f);
		scroll.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(300f, 120f));

		var list = new LinearLayout(LayoutDirection.Vertical)
		{
			Spacing = 6f,
			CrossAxisAlignment = CrossAxisAlignment.Stretch,
		};

		var clicked = new bool[6];
		for (var i = 0; i < 6; i++)
		{
			var index = i;
			var btn = new TextureButton { Name = $"row{i}" };
			btn.SetSize(new Vector2(100f, 40f));
			btn.Clicked += _ => clicked[index] = true;
			list.Add(btn);
		}

		scroll.Add(list);

		var root = new UiRoot();
		root.Add(scroll);
		root.Resize(new Vector2(800f, 600f));

		Assert.True(scroll.MaxScroll > 0f);
		Assert.Equal(0f, scroll.ScrollOffset);
		Assert.Equal(scroll.KnobHeight, scroll.KnobBounds.Height);
		var initialKnobY = scroll.KnobBounds.Y;

		// Click visible first row inside viewport (around y=25)
		root.UpdatePointer(new PointerInput(new Vector2(80f, 25f), true, true, false));
		root.UpdatePointer(new PointerInput(new Vector2(80f, 25f), false, false, true));
		Assert.True(clicked[0]);

		// Click position of clipped row 5 (outside ScrollView bottom=120) should NOT click row 5
		root.UpdatePointer(new PointerInput(new Vector2(80f, 240f), true, true, false));
		root.UpdatePointer(new PointerInput(new Vector2(80f, 240f), false, false, true));
		Assert.False(clicked[5]);

		// Wheel scroll down even while hovering over an interactive child button
		root.UpdatePointer(new PointerInput(new Vector2(80f, 25f), false, false, false, ScrollDelta: -2f));
		Assert.Equal(100f, scroll.ScrollOffset);
		Assert.Equal(scroll.KnobHeight, scroll.KnobBounds.Height);
		Assert.True(scroll.KnobBounds.Y > initialKnobY);

		// Wheel scroll way past bottom clamps to MaxScroll
		root.UpdatePointer(new PointerInput(new Vector2(80f, 25f), false, false, false, ScrollDelta: -100f));
		Assert.Equal(scroll.MaxScroll, scroll.ScrollOffset);
		Assert.Equal(scroll.KnobHeight, scroll.KnobBounds.Height);

		// Wheel scroll back up clamps to 0
		root.UpdatePointer(new PointerInput(new Vector2(80f, 25f), false, false, false, ScrollDelta: 100f));
		Assert.Equal(0f, scroll.ScrollOffset);
		Assert.Equal(initialKnobY, scroll.KnobBounds.Y);

		// Drag scrollbar thumb down to bottom
		var trackCenterX = scroll.Bounds.Right - scroll.PaddingRight - scroll.ScrollbarWidth / 2f;
		root.UpdatePointer(new PointerInput(new Vector2(trackCenterX, 20f), true, true, false));
		root.UpdatePointer(new PointerInput(new Vector2(trackCenterX, 110f), true, false, false));
		root.UpdatePointer(new PointerInput(new Vector2(trackCenterX, 110f), false, false, true));
		Assert.True(scroll.ScrollOffset > 0f);
	}

	[Fact]
	public void ImageAndMapPreviewEmitDrawCalls()
	{
		var dummyBatch = new RecordingSpriteBatch(new StubMeasureBatch());
		var image = new Image
		{
			Texture = new UPath("/assets/client/Textures/Ui/normal#panelBox"),
			NineSlice = new NineSlice(new Rectangle(0, 0, 64, 64), 16, 16, 16, 16),
			Tint = ColorF.White,
		};
		image.SetAnchored(Vector2.Zero, new Vector2(10f, 10f), new Vector2(120f, 80f));
		image.Layout(new Vector2(200f, 200f));
		image.Draw(dummyBatch);
		Assert.Equal(9, dummyBatch.Draws.Count);

		var mapBatch = new RecordingSpriteBatch(new StubMeasureBatch());
		var preview = new MapPreview(CreateTheme()) { ShowSelectionFrame = true };
		preview.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 200f));
		preview.Layout(new Vector2(200f, 200f));
		preview.Draw(mapBatch);

		Assert.False(preview.HasPreview);
		// Background + fallback texture + 9-slice selection frame
		Assert.Equal(1 + 1 + 9, mapBatch.Draws.Count);
		Assert.Equal(MapPreview.DefaultFallbackTexture, mapBatch.Draws[1].Metadata.Texture);

		var previewBatch = new RecordingSpriteBatch(new StubMeasureBatch());
		var previewKey = new UPath("/assets/base/Map/testMap#main");
		preview.SetPreview(previewKey, 1.5f);
		preview.Draw(previewBatch);

		Assert.True(preview.HasPreview);
		Assert.Equal(1 + 1 + 9, previewBatch.Draws.Count);
		Assert.Equal(previewKey, previewBatch.Draws[1].Metadata.Texture);
	}

	[Fact]
	public void ScrollViewKeepsFixedKnobHeightWithoutOverflowAndLaysOutDynamicRows()
	{
		var scroll = new ScrollView(CreateTheme())
		{
			KnobHeight = 32f,
			ScrollbarWidth = 16f,
			ScrollbarSpacing = 6f,
		};
		scroll.SetPadding(8f);
		scroll.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(400f, 300f));

		var list = new LinearLayout(LayoutDirection.Vertical)
		{
			Spacing = 6f,
			CrossAxisAlignment = CrossAxisAlignment.Stretch,
		};
		scroll.Add(list);

		var root = new UiRoot();
		root.Add(scroll);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(0f, scroll.MaxScroll);
		Assert.Equal(32f, scroll.KnobBounds.Height);
		Assert.Null(scroll.KnobNineSlice);

		// Dynamically add rows after initial empty layout (mirrors SkirmishRoom.RebuildPlayerRows)
		var row = new Panel(CreateTheme());
		row.SetSize(new Vector2(100f, 46f));
		list.Add(row);
		scroll.RefreshLayout();

		Assert.True(row.Bounds.Width > 300f);
		Assert.Equal(46f, row.Bounds.Height);
		Assert.Equal(32f, scroll.KnobBounds.Height);
	}

	[Theory]
	[InlineData("zh-CN", 1280, 720)]
	[InlineData("zh-CN", 1024, 800)]
	[InlineData("en", 1280, 720)]
	[InlineData("en", 1024, 800)]
	public void SkirmishRoomXmlLoadsAndFitsBothResolutions(string language, int width, int height)
	{
		var repoRoot = FindRepoRoot();
		var themeToml = File.ReadAllText(Path.Combine(repoRoot, "res", "client", "Themes", "default.toml"));
		var theme = TomlSerializer.Deserialize<UiTheme>(themeToml, TomlDefaults.Options)!;

		var themes = new UiThemeRegistry();
		themes.Add("default", theme);

		var assets = new MemoryFileSystem();
		assets.CreateDirectory("/Bundlers");
		assets.WriteAllText("/Bundlers/zh-CN.ftl",
			File.ReadAllText(Path.Combine(repoRoot, "res", "client", "Bundlers", "zh-CN.ftl")));
		assets.WriteAllText("/Bundlers/en.ftl",
			File.ReadAllText(Path.Combine(repoRoot, "res", "client", "Bundlers", "en.ftl")));

		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = assets,
			BuiltInMods = [new DummyMod()],
			LoadModPackages = false,
			Language = language,
		});

		var assetReader = session.Assets;
		var localization = session.Content.Localization;
		var icons = session.Content.Icons;
		var loader = new UiXmlLoader(
			themes,
			() => assetReader,
			() => localization,
			() => icons);

		var xml = File.ReadAllText(Path.Combine(repoRoot, "res", "client", "UI", "skirmishRoom.ui.xml"));
		var bindings = new UiBindings()
			.OnClick("back", static () => { })
			.OnClick("leave", static () => { })
			.OnClick("addAi", static () => { })
			.OnClick("shuffleTeams", static () => { })
			.OnClick("prevMap", static () => { })
			.OnClick("nextMap", static () => { })
			.OnClick("start", static () => { })
			.OnToggle("toggleLockTeams", static _ => { })
			.OnToggle("toggleAutoBalance", static _ => { })
			.OnToggle("toggleFogOfWar", static _ => { })
			.OnToggle("toggleSandboxMode", static _ => { });

		var root = loader.LoadFromXml(xml, bindings, theme);
		root.Resize(new Vector2(width, height));

		Assert.NotNull(root.Find<ScrollView>("playerScrollView"));
		Assert.NotNull(root.Find<LinearLayout>("playerList"));
		Assert.NotNull(root.Find<MapPreview>("mapPreview"));
		Assert.NotNull(root.Find<Switch>("lockTeamsSwitch"));
		Assert.NotNull(root.Find<Switch>("autoBalanceSwitch"));
		Assert.NotNull(root.Find<Switch>("fogOfWarSwitch"));
		Assert.NotNull(root.Find<Switch>("sandboxModeSwitch"));
		Assert.NotNull(root.Find<TextureButton>("startButton"));
		Assert.NotNull(root.Find<TextureButton>("addAiButton"));
		Assert.NotNull(root.Find<TextureButton>("shuffleTeamsButton"));
		Assert.NotNull(root.Find<Panel>("modStatusBadge"));
		Assert.NotNull(root.Find<Label>("modStatusLabel"));
		Assert.Null(root.Find("ruleTpsRow"));

		Assert.False(root.Find<Switch>("lockTeamsSwitch")!.IsChecked);
		Assert.True(root.Find<Switch>("autoBalanceSwitch")!.IsChecked);
		Assert.True(root.Find<Switch>("fogOfWarSwitch")!.IsChecked);
		Assert.False(root.Find<Switch>("sandboxModeSwitch")!.IsChecked);

		var viewport = new RectangleF(0f, 0f, width, height);
		VerifyTree(root, viewport);
	}

	[Fact]
	public void XmlBindsSwitchAndScrollViewPadding()
	{
		const string xml = """
			<Ui theme="default">
				<ScrollView name="scroll" padding="10,12,14,16" size="300,200">
					<Switch name="toggle" checked="true" onToggle="onChanged" />
				</ScrollView>
			</Ui>
			""";

		var themes = new UiThemeRegistry();
		themes.Add("default", CreateTheme());
		var loader = new UiXmlLoader(themes);

		bool? received = null;
		var bindings = new UiBindings().OnToggle("onChanged", val => received = val);
		var root = loader.LoadFromXml(xml, bindings);
		root.Resize(new Vector2(800f, 600f));

		var scroll = root.Find<ScrollView>("scroll")!;
		Assert.Equal(10f, scroll.PaddingLeft);
		Assert.Equal(12f, scroll.PaddingTop);
		Assert.Equal(14f, scroll.PaddingRight);
		Assert.Equal(16f, scroll.PaddingBottom);

		var toggle = root.Find<Switch>("toggle")!;
		Assert.True(toggle.IsChecked);
		Assert.Null(received);

		toggle.IsChecked = false;
		Assert.False(received);
	}

	private static void VerifyTree(UiElement element, RectangleF viewport)
	{
		if (element is Label label)
			Assert.False(label.Text.StartsWith("@room-", StringComparison.Ordinal),
				$"Label '{label.Name}' retained raw key '{label.Text}'.");

		if (element is TextureButton btn)
		{
			Assert.True(btn.Bounds is { Width: >= 32f, Height: >= 32f },
				$"Button '{btn.Name}' is smaller than 16px nine-slice minimum: {btn.Bounds}.");
			Assert.False(btn.Text.Text.StartsWith("@room-", StringComparison.Ordinal),
				$"Button '{btn.Name}' retained raw key '{btn.Text.Text}'.");
		}

		if (element is Panel panel)
		{
			Assert.True(panel.Bounds is { Width: >= 32f, Height: >= 32f },
				$"Panel '{panel.Name}' is smaller than 16px nine-slice minimum: {panel.Bounds}.");
		}

		if (element.Name is "headerPanel" or "rosterPanel" or "mapPanel" or "rulesPanel" or "footerPanel")
		{
			Assert.True(element.Bounds.Left >= viewport.Left - 0.5f &&
			            element.Bounds.Top >= viewport.Top - 0.5f &&
			            element.Bounds.Right <= viewport.Right + 0.5f &&
			            element.Bounds.Bottom <= viewport.Bottom + 0.5f,
				$"Panel '{element.Name}' ({element.Bounds}) exceeds viewport ({viewport}).");
		}

		foreach (var child in element.Children)
			VerifyTree(child, viewport);
	}

	private sealed class StubMeasureBatch : ISpriteBatch
	{
		public void Begin(Camera2D? camera = null) { }
		public void End() { }
		public void Draw(RenderMetadata metadata, float x, float y) { }
		public void PushClip(RectangleF rect) { }
		public void PopClip() { }
		public void DrawText(string text, int size, float x, float y, uint layer) { }
		public void DrawText(string text, int size, float x, float y, uint layer, ColorF color) { }
		public void DrawText(string text, int size, float x, float y, uint layer, ColorF color, TextOutline outline) { }
		public Vector2 MeasureText(string text, int size) => new(text.Length * size * 0.5f, size);
		public Vector2 MeasureTextOffset(string text, int size) => Vector2.Zero;
	}
}
