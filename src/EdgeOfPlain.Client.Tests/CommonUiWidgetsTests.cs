using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Api.UI;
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

public sealed class CommonUiWidgetsTests
{
	private sealed class DummyMod : Mod
	{
		public override ModInfo ModInfo { get; } = new("base", new Version(1, 0, 0));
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

	private static UiTheme CreateTheme() => new UiTheme
	{
		BasePath = "/assets/client/Textures/Ui/normal",
	}
		.SetTexture(UiThemeKeys.Textures.ProgressBackground, "#progressBackground")
		.SetNineSlice(UiThemeKeys.NineSlices.Progress, new NineSlice(new Rectangle(0, 0, 32, 12), 4, 4, 4, 4))
		.SetTexture(UiThemeKeys.Textures.ProgressFill, "#progressFill")
		.SetNineSlice(UiThemeKeys.NineSlices.ProgressFill, new NineSlice(new Rectangle(0, 0, 32, 12), 4, 4, 4, 4))
		.SetTexture(UiThemeKeys.Textures.ScrollBackground, "#scrollBackground")
		.SetNineSlice(UiThemeKeys.NineSlices.ScrollBox, new NineSlice(new Rectangle(0, 0, 16, 32), 4, 4, 4, 4))
		.SetTexture(UiThemeKeys.Textures.ScrollKnob, "#scrollKnob");

	[Fact]
	public void MinimapWideMapUsesTopAndBottomBlackLetterboxBars()
	{
		var mapTexture = new UPath("/assets/base/Map/wide#main");
		var minimap = new Minimap
		{
			MapTexture = mapTexture,
			MapAspectRatio = 2f,
		};
		minimap.SetAnchored(Vector2.Zero, new Vector2(10f, 20f), new Vector2(200f, 200f));
		minimap.Layout(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(10f, 20f, 200f, 200f), minimap.ContentBounds);
		Assert.Equal(new RectangleF(10f, 70f, 200f, 100f), minimap.MapBounds);

		var batch = new RecordingSpriteBatch(new StubMeasureBatch());
		minimap.Draw(batch);

		Assert.Equal(3, batch.Draws.Count);
		// Letterbox fills full content area with black
		Assert.Equal(ColorF.Black, batch.Draws[0].Metadata.Color);
		Assert.Null(batch.Draws[0].Metadata.Texture);
		Assert.Equal(10f, batch.Draws[0].X);
		Assert.Equal(20f, batch.Draws[0].Y);
		Assert.Equal(new Vector2(200f, 200f), batch.Draws[0].Metadata.Size);

		// Map background sits in fitted rect
		Assert.Equal(10f, batch.Draws[1].X);
		Assert.Equal(70f, batch.Draws[1].Y);
		Assert.Equal(new Vector2(200f, 100f), batch.Draws[1].Metadata.Size);

		// Map texture sits centered in fitted rect
		Assert.Equal(mapTexture, batch.Draws[2].Metadata.Texture);
		Assert.Equal(10f, batch.Draws[2].X);
		Assert.Equal(70f, batch.Draws[2].Y);
		Assert.Equal(new Vector2(200f, 100f), batch.Draws[2].Metadata.Size);
	}

	[Fact]
	public void MinimapTallMapUsesLeftAndRightBlackPillarboxBarsWithPadding()
	{
		var mapTexture = new UPath("/assets/base/Map/tall#main");
		var minimap = new Minimap();
		minimap.SetPadding(10f, 20f);
		minimap.SetMap(mapTexture, 0.5f);
		minimap.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(220f, 240f));
		minimap.Layout(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(10f, 20f, 200f, 200f), minimap.ContentBounds);
		Assert.Equal(new RectangleF(60f, 20f, 100f, 200f), minimap.MapBounds);

		var batch = new RecordingSpriteBatch(new StubMeasureBatch());
		minimap.Draw(batch);

		Assert.Equal(3, batch.Draws.Count);
		Assert.Equal(ColorF.Black, batch.Draws[0].Metadata.Color);
		Assert.Equal(new Vector2(200f, 200f), batch.Draws[0].Metadata.Size);
		Assert.Equal(60f, batch.Draws[2].X);
		Assert.Equal(20f, batch.Draws[2].Y);
		Assert.Equal(new Vector2(100f, 200f), batch.Draws[2].Metadata.Size);
	}

	[Fact]
	public void MinimapConvertsCoordinatesAndHandlesLetterboxAndDragNavigation()
	{
		var minimap = new Minimap();
		minimap.SetMap(new UPath("/assets/base/Map/rect#main"), new RectangleF(100f, 200f, 800f, 400f));
		minimap.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 200f));

		var root = new UiRoot();
		root.Add(minimap);
		root.Resize(new Vector2(800f, 600f));

		// Map aspect 2:1 inside 200x200 => (0, 50, 200, 100)
		Assert.Equal(new RectangleF(0f, 50f, 200f, 100f), minimap.MapBounds);
		Assert.True(minimap.TryScreenToNormalized(new Vector2(100f, 100f), out var uv));
		Assert.Equal(new Vector2(0.5f, 0.5f), uv);
		Assert.True(minimap.TryScreenToWorld(new Vector2(100f, 100f), out var world));
		Assert.Equal(new Vector2(500f, 400f), world);
		Assert.Equal(new Vector2(100f, 100f), minimap.WorldToScreen(new Vector2(500f, 400f)));
		Assert.False(minimap.TryScreenToNormalized(new Vector2(100f, 10f), out _));

		var events = new List<MinimapInteraction>();
		minimap.Navigated += (_, interaction) => events.Add(interaction);

		// Click on top black letterbox bar: consumed, but does not navigate by default
		var consumed = root.UpdatePointer(new PointerInput(new Vector2(100f, 10f), true, true, false));
		root.UpdatePointer(new PointerInput(new Vector2(100f, 10f), false, false, true));
		Assert.True(consumed);
		Assert.Empty(events);

		// Click inside map, drag outside bottom-right, then release
		root.UpdatePointer(new PointerInput(new Vector2(50f, 75f), true, true, false));
		Assert.True(minimap.IsDragging);
		root.UpdatePointer(new PointerInput(new Vector2(300f, 400f), true, false, false));
		root.UpdatePointer(new PointerInput(new Vector2(300f, 400f), false, false, true));
		Assert.False(minimap.IsDragging);

		Assert.Equal(2, events.Count);
		Assert.False(events[0].IsDrag);
		Assert.Equal(new Vector2(0.25f, 0.25f), events[0].NormalizedPosition);
		Assert.Equal(new Vector2(300f, 300f), events[0].WorldPosition);
		Assert.True(events[1].IsDrag);
		Assert.Equal(new Vector2(1f, 1f), events[1].NormalizedPosition);
		Assert.Equal(new Vector2(900f, 600f), events[1].WorldPosition);

		// AllowLetterboxNavigation clamps clicks on black bars into [0, 1]
		minimap.AllowLetterboxNavigation = true;
		root.UpdatePointer(new PointerInput(new Vector2(100f, 10f), true, true, false));
		root.UpdatePointer(new PointerInput(new Vector2(100f, 10f), false, false, true));
		Assert.Equal(3, events.Count);
		Assert.Equal(new Vector2(0.5f, 0f), events[2].NormalizedPosition);
	}

	[Fact]
	public void MinimapDrawsClippedMarkersAndFourEdgeCameraViewport()
	{
		var minimap = new Minimap
		{
			CameraRectColor = ColorF.Yellow,
			CameraRectThickness = 2f,
		};
		minimap.SetMap(null, new RectangleF(0f, 0f, 1000f, 500f));
		minimap.AddMarker(new Vector2(500f, 250f), ColorF.Red, 6f);
		minimap.SetCameraViewport(new Camera2D(new Vector2(500f, 250f), Zoom: 2f), new Vector2(400f, 200f));
		minimap.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 200f));
		minimap.Layout(new Vector2(800f, 600f));

		var batch = new RecordingSpriteBatch(new StubMeasureBatch());
		minimap.Draw(batch);

		Assert.Single(batch.Clips);
		Assert.Equal(minimap.MapBounds, batch.Clips[0]);
		Assert.Equal(0, batch.ActiveClipDepth);

		// Letterbox + MapBg + 1 Marker + 4 CameraRect edges
		Assert.Equal(7, batch.Draws.Count);
		Assert.Equal(ColorF.Red, batch.Draws[2].Metadata.Color);
		Assert.Equal(new Vector2(6f, 6f), batch.Draws[2].Metadata.Size);
		Assert.Equal(97f, batch.Draws[2].X);
		Assert.Equal(97f, batch.Draws[2].Y);

		for (var i = 3; i < 7; i++)
			Assert.Equal(ColorF.Yellow, batch.Draws[i].Metadata.Color);
	}

	[Fact]
	public void ProgressBarAppliesThemeAndHandlesRangeDirectionsPaddingAndClip()
	{
		var theme = CreateTheme();
		var themed = new ProgressBar(theme);
		Assert.Equal(new UPath("/assets/client/Textures/Ui/normal#progressBackground"), themed.TrackTexture);
		Assert.Equal(new UPath("/assets/client/Textures/Ui/normal#progressFill"), themed.FillTexture);
		Assert.NotNull(themed.TrackNineSlice);
		Assert.NotNull(themed.FillNineSlice);

		var bar = new ProgressBar
		{
			Value = 50f,
			MaxValue = 100f,
		};
		Assert.Equal(0.5f, bar.NormalizedValue);
		Assert.Equal(50f, bar.ClampedValue);

		bar.Value = 150f;
		Assert.Equal(100f, bar.ClampedValue);
		Assert.Equal(1f, bar.NormalizedValue);

		bar.NormalizedValue = 0.25f;
		Assert.Equal(25f, bar.Value);

		bar.SetFillPadding(10f, 2f, 10f, 2f);
		bar.SetAnchored(Vector2.Zero, new Vector2(0f, 0f), new Vector2(120f, 24f));
		bar.Layout(new Vector2(400f, 300f));

		// Inner area: (10, 2, 100, 20), 25% progress
		bar.FillDirection = ProgressFillDirection.LeftToRight;
		Assert.Equal(new RectangleF(10f, 2f, 25f, 20f), bar.FillBounds);

		bar.FillDirection = ProgressFillDirection.RightToLeft;
		Assert.Equal(new RectangleF(85f, 2f, 25f, 20f), bar.FillBounds);

		bar.FillDirection = ProgressFillDirection.BottomToTop;
		Assert.Equal(new RectangleF(10f, 17f, 100f, 5f), bar.FillBounds);

		bar.FillDirection = ProgressFillDirection.TopToBottom;
		Assert.Equal(new RectangleF(10f, 2f, 100f, 5f), bar.FillBounds);

		// Zero progress skips fill draw
		bar.SetValue(0f);
		var zeroBatch = new RecordingSpriteBatch(new StubMeasureBatch());
		bar.Draw(zeroBatch);
		Assert.Single(zeroBatch.Draws);

		// ClipFill clips to FillBounds and draws full inner rect
		bar.SetValue(50f);
		bar.FillDirection = ProgressFillDirection.LeftToRight;
		bar.ClipFill = true;
		bar.ShowPercentage = true;
		var clipBatch = new RecordingSpriteBatch(new StubMeasureBatch());
		bar.Draw(clipBatch);

		Assert.Single(clipBatch.Clips);
		Assert.Equal(new RectangleF(10f, 2f, 50f, 20f), clipBatch.Clips[0]);
		Assert.Equal(0, clipBatch.ActiveClipDepth);
		Assert.Equal(2, clipBatch.Draws.Count);
		Assert.Equal(new Vector2(100f, 20f), clipBatch.Draws[1].Metadata.Size);
		Assert.Single(clipBatch.Texts);
		Assert.Equal("50%", clipBatch.Texts[0].Content);
		Assert.Equal((uint)(bar.Layer + 2), clipBatch.Texts[0].Layer);

		// Explicit Text overrides ShowPercentage
		bar.Text = "Loading";
		var textBatch = new RecordingSpriteBatch(new StubMeasureBatch());
		bar.Draw(textBatch);
		Assert.Single(textBatch.Texts);
		Assert.Equal("Loading", textBatch.Texts[0].Content);
	}

	[Fact]
	public void GridLayoutArrangesFixedColumnsFixedRowsStretchAndAutoWrap()
	{
		// Fixed columns + fixed cell size, skipping hidden child
		var fixedGrid = new GridLayout(2)
		{
			CellSize = new Vector2(50f, 30f),
			Spacing = new Vector2(10f, 6f),
		};
		fixedGrid.SetPadding(4f);
		fixedGrid.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 200f));

		var items = new UiElement[4];
		for (var i = 0; i < 4; i++)
		{
			items[i] = new UiElement();
			fixedGrid.Add(items[i]);
		}
		items[1].Visible = false;
		fixedGrid.Layout(new Vector2(400f, 400f));

		Assert.Equal(new RectangleF(4f, 4f, 50f, 30f), items[0].Bounds);
		Assert.Equal(new RectangleF(64f, 4f, 50f, 30f), items[2].Bounds);
		Assert.Equal(new RectangleF(4f, 40f, 50f, 30f), items[3].Bounds);

		// Fixed rows + vertical flow (column-major)
		var verticalGrid = new GridLayout
		{
			Rows = 2,
			FlowDirection = LayoutDirection.Vertical,
			CellSize = new Vector2(40f, 20f),
			Spacing = new Vector2(5f, 4f),
		};
		verticalGrid.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 100f));
		var vItems = new[] { new UiElement(), new UiElement(), new UiElement() };
		foreach (var item in vItems) verticalGrid.Add(item);
		verticalGrid.Layout(new Vector2(400f, 400f));

		Assert.Equal(new RectangleF(0f, 0f, 40f, 20f), vItems[0].Bounds);
		Assert.Equal(new RectangleF(0f, 24f, 40f, 20f), vItems[1].Bounds);
		Assert.Equal(new RectangleF(45f, 0f, 40f, 20f), vItems[2].Bounds);

		// Stretch cell width with fixed columns (CellSize.X == 0)
		var stretchGrid = new GridLayout(4)
		{
			CellSize = new Vector2(0f, 48f),
			SpacingX = 10f,
			SpacingY = 8f,
		};
		stretchGrid.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(430f, 100f));
		var s0 = new UiElement();
		var s1 = new UiElement();
		stretchGrid.Add(s0, s1);
		stretchGrid.Layout(new Vector2(800f, 600f));
		// (430 - 30) / 4 = 100
		Assert.Equal(new RectangleF(0f, 0f, 100f, 48f), s0.Bounds);
		Assert.Equal(new RectangleF(110f, 0f, 100f, 48f), s1.Bounds);

		stretchGrid.SetSize(new Vector2(230f, 100f));
		stretchGrid.Layout(new Vector2(800f, 600f));
		// (230 - 30) / 4 = 50
		Assert.Equal(new RectangleF(0f, 0f, 50f, 48f), s0.Bounds);
		Assert.Equal(new RectangleF(60f, 0f, 50f, 48f), s1.Bounds);

		// Auto-wrap reflows when resized
		var wrapGrid = new GridLayout
		{
			CellSize = new Vector2(60f, 40f),
			Spacing = new Vector2(10f, 10f),
		};
		wrapGrid.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 200f));
		var wItems = new[] { new UiElement(), new UiElement(), new UiElement(), new UiElement() };
		foreach (var item in wItems) wrapGrid.Add(item);
		wrapGrid.Layout(new Vector2(800f, 600f));
		// floor((200+10)/(60+10)) = 3 cols
		Assert.Equal(new RectangleF(140f, 0f, 60f, 40f), wItems[2].Bounds);
		Assert.Equal(new RectangleF(0f, 50f, 60f, 40f), wItems[3].Bounds);

		wrapGrid.SetSize(new Vector2(130f, 200f));
		wrapGrid.Layout(new Vector2(800f, 600f));
		// floor((130+10)/(60+10)) = 2 cols
		Assert.Equal(new RectangleF(0f, 50f, 60f, 40f), wItems[2].Bounds);
		Assert.Equal(new RectangleF(70f, 50f, 60f, 40f), wItems[3].Bounds);
	}

	[Fact]
	public void GridLayoutSupportsAlignmentFitContentAndScrollViewIntegration()
	{
		var alignedGrid = new GridLayout(2)
		{
			CellSize = new Vector2(60f, 40f),
			Spacing = new Vector2(10f, 10f),
			StretchChildren = false,
			ContentHorizontalAlignment = HorizontalAlignment.Center,
			ContentVerticalAlignment = VerticalAlignment.Bottom,
			CellHorizontalAlignment = HorizontalAlignment.Right,
			CellVerticalAlignment = VerticalAlignment.Bottom,
		};
		alignedGrid.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 100f));

		var child = new UiElement();
		child.SetSize(new Vector2(20f, 10f));
		alignedGrid.Add(child);
		alignedGrid.Layout(new Vector2(400f, 400f));
		// Block is 60x40 => originX = (200-60)/2 = 70, originY = 100-40 = 60
		// Inside cell (70, 60, 60, 40), child 20x10 right/bottom => (110, 90, 20, 10)
		Assert.Equal(new RectangleF(110f, 90f, 20f, 10f), child.Bounds);

		var fitGrid = new GridLayout(2)
		{
			CellSize = new Vector2(50f, 30f),
			Spacing = new Vector2(10f, 8f),
			FitContent = true,
		};
		fitGrid.SetPadding(5f);
		fitGrid.Add(new UiElement(), new UiElement(), new UiElement());
		fitGrid.SetAligned(HorizontalAlignment.Center, VerticalAlignment.Center);

		var root = new UiRoot();
		root.Add(fitGrid);
		root.Resize(new Vector2(400f, 300f));
		// 2 cols x 2 rows => block = 110x68, + padding 10 = 120x78
		Assert.Equal(new RectangleF(140f, 111f, 120f, 78f), fitGrid.Bounds);

		// ScrollView + auto-wrap GridLayout (scrollbar reserve triggers reflow)
		var scroll = new ScrollView(CreateTheme())
		{
			ScrollbarWidth = 16f,
			ScrollbarSpacing = 4f,
			AutoHideScrollbar = true,
			ScrollStep = 40f,
		};
		scroll.SetPadding(10f);
		scroll.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(220f, 120f));

		var grid = new GridLayout
		{
			CellSize = new Vector2(60f, 40f),
			Spacing = new Vector2(10f, 10f),
		};
		for (var i = 0; i < 9; i++)
		{
			var btn = new TextureButton();
			grid.Add(btn);
		}
		scroll.Add(grid);

		var scrollRoot = new UiRoot();
		scrollRoot.Add(scroll);
		scrollRoot.Resize(new Vector2(800f, 600f));

		// Initial inner width = 200 => 3 cols x 3 rows = 140px > 100px viewport => scrollbar appears
		// Narrowed width = 200 - 20 = 180 => floor((180+10)/(60+10)) = 2 cols x 5 rows = 240px
		Assert.Equal(240f, scroll.ContentHeight);
		Assert.Equal(140f, scroll.MaxScroll);

		scrollRoot.UpdatePointer(new PointerInput(new Vector2(50f, 50f), false, false, false, ScrollDelta: -2f));
		Assert.Equal(80f, scroll.ScrollOffset);
	}

	[Fact]
	public void XmlLoaderBindsMinimapProgressBarAndGridTags()
	{
		var assets = new MemoryFileSystem();
		assets.CreateDirectory("/Bundlers");
		assets.WriteAllText("/Bundlers/en.ftl", "hp-label = Health\n");
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = assets,
			BuiltInMods = [new DummyMod()],
			LoadModPackages = false,
			Language = "en",
		});

		var themes = new UiThemeRegistry();
		themes.Add("default", CreateTheme());
		var assetReader = session.Assets;
		var localization = session.Content.Localization;
		var loader = new UiXmlLoader(themes, () => assetReader, () => localization);

		MinimapInteraction? navigated = null;
		var bindings = new UiBindings().OnMinimapNavigate("onMapNav", interaction => navigated = interaction);

		const string xml = """
			<Ui theme="default">
				<Minimap name="map"
				         size="200,200"
				         aspectRatio="2"
				         padding="0"
				         letterboxColor="#000000FF"
				         mapBackgroundColor="#101820FF"
				         cameraRectColor="#FFFF00FF"
				         cameraRectThickness="2"
				         onNavigate="onMapNav" />
				<ProgressBar name="hp"
				             value="40"
				             maxValue="80"
				             fillPadding="2"
				             direction="RightToLeft"
				             fontSize="12"
				             textColor="White"
				             showPercentage="true">@hp-label</ProgressBar>
				<GridLayout name="gridA"
				            columns="3"
				            cellSize="40,40"
				            spacing="6,4"
				            padding="8"
				            contentAlign="Center,Top"
				            cellAlign="Left,Bottom"
				            flowDirection="Horizontal"
				            size="200,120">
					<UiElement />
				</GridLayout>
				<Grid name="gridB" columns="2" size="100,100" />
			</Ui>
			""";

		var root = loader.LoadFromXml(xml, bindings);
		root.Resize(new Vector2(800f, 600f));

		var map = Assert.IsType<Minimap>(root.Find("map"));
		Assert.Equal(2f, map.MapAspectRatio);
		Assert.Equal(ColorF.Black, map.LetterboxColor);
		Assert.Equal(ColorF.Yellow, map.CameraRectColor);
		Assert.Equal(2f, map.CameraRectThickness);

		root.UpdatePointer(new PointerInput(new Vector2(100f, 100f), true, true, false));
		root.UpdatePointer(new PointerInput(new Vector2(100f, 100f), false, false, true));
		Assert.NotNull(navigated);
		Assert.Equal(new Vector2(0.5f, 0.5f), navigated!.Value.NormalizedPosition);

		var hp = Assert.IsType<ProgressBar>(root.Find("hp"));
		Assert.Equal(0.5f, hp.NormalizedValue);
		Assert.Equal(ProgressFillDirection.RightToLeft, hp.FillDirection);
		Assert.Equal(2f, hp.FillPaddingLeft);
		Assert.Equal(12, hp.TextSize);
		Assert.Equal("Health", hp.Text);

		var gridA = Assert.IsType<GridLayout>(root.Find("gridA"));
		Assert.Equal(3, gridA.Columns);
		Assert.Equal(new Vector2(40f, 40f), gridA.CellSize);
		Assert.Equal(new Vector2(6f, 4f), gridA.Spacing);
		Assert.Equal(8f, gridA.PaddingLeft);
		Assert.Equal(HorizontalAlignment.Center, gridA.ContentHorizontalAlignment);
		Assert.Equal(VerticalAlignment.Top, gridA.ContentVerticalAlignment);
		Assert.Equal(HorizontalAlignment.Left, gridA.CellHorizontalAlignment);
		Assert.Equal(VerticalAlignment.Bottom, gridA.CellVerticalAlignment);

		var gridB = Assert.IsType<GridLayout>(root.Find("gridB"));
		Assert.Equal(2, gridB.Columns);
	}
}
