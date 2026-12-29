using System;
using System.Drawing;
using System.Linq;
using System.Numerics;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Layouts;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using Xunit;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Client.Tests;

public sealed class DropdownTests
{
	private sealed class TestMod : Mod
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
		.SetTexture(UiThemeKeys.Textures.ArrowDown, "#arrowDown")
		.SetTexture(UiThemeKeys.Textures.ArrowUp, "#arrowUp")
		.SetTexture(UiThemeKeys.Textures.ScrollBackground, "#scrollBackground")
		.SetNineSlice(UiThemeKeys.NineSlices.ScrollBox, new NineSlice(new Rectangle(0, 0, 16, 32), 4, 4, 4, 4))
		.SetTexture(UiThemeKeys.Textures.ScrollKnob, "#scrollKnob")
		.SetNineSlice(UiThemeKeys.NineSlices.ScrollKnob, new NineSlice(new Rectangle(0, 0, 16, 32), 4, 10, 4, 10));

	private static void Click(UiRoot root, Vector2 point)
	{
		root.UpdatePointer(new PointerInput(point, true, true, false));
		root.UpdatePointer(new PointerInput(point, false, false, true));
	}

	[Fact]
	public void OpenSelectItemFiresEventAndCloses()
	{
		var dropdown = new Dropdown(CreateTheme())
		{
			PlaceholderText = "Select...",
			ItemHeight = 34f,
			PopupSpacing = 2f,
			PopupPadding = 6f,
		};
		dropdown.AddItem("Team 1", 0);
		dropdown.AddItem("Team 2", 1);
		dropdown.AddItem("Team 3", 2);
		dropdown.SetAnchored(Vector2.Zero, new Vector2(100f, 100f), new Vector2(200f, 36f));

		var root = new UiRoot();
		root.Add(dropdown);
		root.Resize(new Vector2(1280f, 720f));

		var selectedEvents = 0;
		var lastIndex = -1;
		dropdown.SelectionChanged += (_, idx) =>
		{
			selectedEvents++;
			lastIndex = idx;
		};

		Click(root, new Vector2(150f, 118f));
		Assert.True(dropdown.IsOpen);

		// Option index 2 center Y = popup.Top (138) + padding (6) + 2*34 + 17 = 229
		var item2Point = new Vector2(150f, dropdown.PopupBounds.Y + 6f + 2f * 34f + 17f);
		Click(root, item2Point);

		Assert.False(dropdown.IsOpen);
		Assert.Equal(2, dropdown.SelectedIndex);
		Assert.Equal("Team 3", dropdown.SelectedText);
		Assert.Equal(2, dropdown.SelectedValue);
		Assert.Equal(1, selectedEvents);
		Assert.Equal(2, lastIndex);
	}

	[Fact]
	public void ClickingOutsideOrHeaderClosesWithoutReopeningOrLeaking()
	{
		var dropdown = new Dropdown(CreateTheme());
		dropdown.SetItems(["Alpha", "Beta"]);
		dropdown.SetAnchored(Vector2.Zero, new Vector2(50f, 50f), new Vector2(180f, 36f));

		var behindClicks = 0;
		var sideButton = new TextureButton(CreateTheme());
		sideButton.SetAnchored(Vector2.Zero, new Vector2(400f, 50f), new Vector2(120f, 36f));
		sideButton.Clicked += _ => behindClicks++;

		var root = new UiRoot();
		root.Add(dropdown, sideButton);
		root.Resize(new Vector2(1280f, 720f));

		// Open then click header again -> closes and stays closed
		Click(root, new Vector2(100f, 68f));
		Assert.True(dropdown.IsOpen);
		Click(root, new Vector2(100f, 68f));
		Assert.False(dropdown.IsOpen);

		// Open then click outside button -> closes popup and consumes click
		Click(root, new Vector2(100f, 68f));
		Assert.True(dropdown.IsOpen);
		Click(root, new Vector2(450f, 68f));
		Assert.False(dropdown.IsOpen);
		Assert.Equal(0, behindClicks);
	}

	[Fact]
	public void OpeningSecondDropdownClosesFirst()
	{
		var first = new Dropdown(CreateTheme());
		first.SetItems(["A", "B"]);
		first.SetAnchored(Vector2.Zero, new Vector2(20f, 20f), new Vector2(160f, 36f));

		var second = new Dropdown(CreateTheme());
		second.SetItems(["X", "Y"]);
		second.SetAnchored(Vector2.Zero, new Vector2(220f, 20f), new Vector2(160f, 36f));

		var root = new UiRoot();
		root.Add(first, second);
		root.Resize(new Vector2(1280f, 720f));

		first.Open();
		Assert.True(first.IsOpen);

		second.Open();
		Assert.False(first.IsOpen);
		Assert.True(second.IsOpen);
	}

	[Fact]
	public void DropdownInsideScrollViewEscapesClipAndBeatsSiblingZOrder()
	{
		var scroll = new ScrollView(CreateTheme());
		scroll.SetPadding(8f);
		scroll.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(320f, 120f));

		var list = new LinearLayout(LayoutDirection.Vertical)
		{
			Spacing = 6f,
			CrossAxisAlignment = CrossAxisAlignment.Stretch,
		};

		var dropdown = new Dropdown(CreateTheme()) { ItemHeight = 34f, PopupPadding = 6f, PopupSpacing = 2f };
		dropdown.SetItems(["Map A", "Map B", "Map C"]);
		dropdown.SetSize(new Vector2(200f, 36f));

		var underClicked = false;
		var underButton = new TextureButton(CreateTheme());
		underButton.SetSize(new Vector2(200f, 40f));
		underButton.Clicked += _ => underClicked = true;

		list.Add(dropdown, underButton);
		scroll.Add(list);

		var root = new UiRoot();
		root.Add(scroll);
		root.Resize(new Vector2(1280f, 720f));

		Click(root, new Vector2(120f, dropdown.Bounds.Y + 18f));
		Assert.True(dropdown.IsOpen);
		// Popup extends below the ScrollView bottom (160)
		Assert.True(dropdown.PopupBounds.Bottom > scroll.Bounds.Bottom);

		// Click item 0 directly over underButton inside ScrollView
		var item0 = new Vector2(120f, dropdown.PopupBounds.Y + 6f + 17f);
		Assert.True(underButton.Bounds.Contains(item0.X, item0.Y));

		Click(root, item0);
		Assert.False(underClicked);
		Assert.Equal(0, dropdown.SelectedIndex);
		Assert.False(dropdown.IsOpen);
	}

	[Fact]
	public void DropdownFlipsUpwardNearBottomEdge()
	{
		var dropdown = new Dropdown(CreateTheme()) { ItemHeight = 34f, MaxVisibleItems = 5, PopupSpacing = 2f };
		dropdown.SetItems(["1", "2", "3", "4", "5"]);
		dropdown.SetAnchored(Vector2.Zero, new Vector2(100f, 670f), new Vector2(200f, 36f));

		var root = new UiRoot();
		root.Add(dropdown);
		root.Resize(new Vector2(1280f, 720f));

		dropdown.Open();
		Assert.True(dropdown.IsOpen);
		Assert.True(dropdown.PopupBounds.Bottom <= dropdown.Bounds.Top);
		Assert.True(dropdown.PopupBounds.Top >= 0f);
	}

	[Fact]
	public void LongListScrollsByWheelAndDrawsFixedKnobSize()
	{
		var dropdown = new Dropdown(CreateTheme())
		{
			ItemHeight = 34f,
			MaxVisibleItems = 4,
			PopupPadding = 6f,
			ScrollbarWidth = 16f,
			ScrollbarKnobHeight = 32f,
		};
		dropdown.SetItems(Enumerable.Range(0, 12).Select(i => $"Item {i}"));
		dropdown.SetAnchored(Vector2.Zero, new Vector2(100f, 100f), new Vector2(200f, 36f));

		var root = new UiRoot();
		root.Add(dropdown);
		root.Resize(new Vector2(1280f, 720f));

		dropdown.Open();
		Assert.True(dropdown.IsOpen);

		// Scroll down 5 items
		var center = new Vector2(dropdown.PopupBounds.X + 80f, dropdown.PopupBounds.Y + 60f);
		root.UpdatePointer(new PointerInput(center, false, false, false, ScrollDelta: -5f));

		// Verify knob draw call has fixed 16x32 size
		var batch = new RecordingSpriteBatch(new StubMeasureBatch());
		root.Draw(batch);
		var knobDraw = batch.Draws.FirstOrDefault(d =>
			d.Metadata.Texture is { IsNull: false, IsEmpty: false } tex &&
			tex.FullName.EndsWith("#scrollKnob", StringComparison.Ordinal));
		Assert.NotNull(knobDraw.Metadata);
		Assert.Equal(new Vector2(16f, 32f), knobDraw.Metadata.Size);

		// Click first visible row after scrolling 5 items down -> should select Item 5
		var firstVisibleCenter = new Vector2(dropdown.PopupBounds.X + 80f, dropdown.PopupBounds.Y + 6f + 17f);
		Click(root, firstVisibleCenter);
		Assert.Equal(5, dropdown.SelectedIndex);
		Assert.Equal("Item 5", dropdown.SelectedText);
	}

	[Fact]
	public void DisabledItemsCannotBeSelectedAndDetachingClosesPopup()
	{
		var dropdown = new Dropdown(CreateTheme()) { ItemHeight = 34f, PopupPadding = 6f };
		dropdown.AddItem("Enabled", "e", enabled: true);
		dropdown.AddItem("Disabled", "d", enabled: false);
		dropdown.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(180f, 36f));

		var root = new UiRoot();
		root.Add(dropdown);
		root.Resize(new Vector2(1280f, 720f));

		dropdown.Open();
		var disabledPoint = new Vector2(100f, dropdown.PopupBounds.Y + 6f + 34f + 17f);
		Click(root, disabledPoint);
		Assert.True(dropdown.IsOpen);
		Assert.Equal(-1, dropdown.SelectedIndex);

		// Detaching closes active popup during next pointer/draw validation
		root.Remove(dropdown);
		root.UpdatePointer(new PointerInput(new Vector2(10f, 10f), false, false, false));
		Assert.False(dropdown.IsOpen);

		// Disabled dropdown cannot open
		root.Add(dropdown);
		dropdown.Enabled = false;
		dropdown.Open();
		Assert.False(dropdown.IsOpen);
	}

	[Theory]
	[InlineData("""<Dropdown name="dd" items="@a,@b,@c" selectedIndex="1" placeholder="@none" onSelect="pick" size="200,36" />""")]
	[InlineData("""<Dropdown name="dd" selectedIndex="1" items="@a,@b,@c" placeholder="@none" onSelect="pick" size="200,36" />""")]
	public void XmlLoadsDropdownInEitherAttributeOrder(string dropdownXml)
	{
		var assets = new MemoryFileSystem();
		assets.CreateDirectory("/Bundlers");
		assets.WriteAllText("/Bundlers/en.ftl", """
			a = Alpha
			b = Beta
			c = Gamma
			none = Choose one
			""");

		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = assets,
			BuiltInMods = [new TestMod()],
			LoadModPackages = false,
			Language = "en",
		});

		var themes = new UiThemeRegistry();
		themes.Add("default", CreateTheme());
		var assetReader = session.Assets;
		var localization = session.Content.Localization;
		var loader = new UiXmlLoader(themes, () => assetReader, () => localization);

		var callbackCount = 0;
		var picked = -1;
		var bindings = new UiBindings().OnSelect("pick", idx =>
		{
			callbackCount++;
			picked = idx;
		});

		var xml = $"""<Ui theme="default">{dropdownXml}</Ui>""";
		var root = loader.LoadFromXml(xml, bindings);
		root.Resize(new Vector2(800f, 600f));

		var dd = root.Find<Dropdown>("dd")!;
		Assert.Equal(3, dd.Items.Count);
		Assert.Equal("Alpha", dd.Items[0].Text);
		Assert.Equal("Beta", dd.Items[1].Text);
		Assert.Equal("Gamma", dd.Items[2].Text);
		Assert.Equal("Choose one", dd.PlaceholderText);
		Assert.Equal(1, dd.SelectedIndex);
		Assert.Equal(0, callbackCount);

		dd.SelectedIndex = 2;
		Assert.Equal(1, callbackCount);
		Assert.Equal(2, picked);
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
