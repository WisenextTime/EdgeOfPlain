using System;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Api.Rendering;
using EdgeOfPlain.Client.Rendering;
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
// ReSharper disable UnusedAutoPropertyAccessor.Local

namespace EdgeOfPlain.Client.Tests;

public sealed class UiXmlLoaderTests : IDisposable
{
	private readonly UiTheme _testTheme;
	private readonly UiThemeRegistry _themes = new();
	private readonly UiXmlLoader _loader;
	private readonly EngineSession _session;

	public UiXmlLoaderTests()
	{
		var assets = new MemoryFileSystem();
		assets.CreateDirectory("/Bundlers");
		assets.WriteAllText("/Bundlers/en.ftl", """
			game-title = Edge of Plain
			single = Singleplayer
			multiplayer = Multiplayer
			options = Options
			mods = Mods
			exit = Exit
			""");
		_session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = assets,
			BuiltInMods = [new TestLocMod()],
			LoadModPackages = false,
			Language = "en",
		});

		_testTheme = new UiTheme
		{
			BasePath = "/assets/client/Textures/Ui/normal",
		}
			.SetTexture(UiThemeKeys.Textures.Panel, "#panel")
			.SetNineSlice(UiThemeKeys.NineSlices.Panel, new NineSlice(new Rectangle(0, 0, 64, 64), 16, 16, 16, 16))
			.SetTexture(UiThemeKeys.Textures.ButtonNormal, "#button")
			.SetTexture(UiThemeKeys.Textures.ButtonHover, "#buttonHover")
			.SetTexture(UiThemeKeys.Textures.ButtonPressed, "#buttonPressed")
			.SetTexture(UiThemeKeys.Textures.ButtonDisable, "#buttonDisable")
			.SetNineSlice(UiThemeKeys.NineSlices.Button, new NineSlice(new Rectangle(0, 0, 64, 64), 16, 16, 16, 16))
			.SetTexture(UiThemeKeys.Textures.ColoredButtonBackground, string.Empty)
			.SetColor(UiThemeKeys.Colors.ColoredButtonNormal, new ColorF(10, 20, 30, 255))
			.SetColor(UiThemeKeys.Colors.ColoredButtonHover, new ColorF(40, 50, 60, 255))
			.SetColor(UiThemeKeys.Colors.ColoredButtonPressed, new ColorF(5, 10, 15, 255))
			.SetColor(UiThemeKeys.Colors.ColoredButtonDisable, new ColorF(2, 2, 2, 255))
			.SetColor(UiThemeKeys.Colors.ColoredButtonBorder, ColorF.White)
			.SetColor(UiThemeKeys.Colors.ColoredButtonDisableBorder, ColorF.Gray);
		_themes.Add("default", _testTheme);
		_loader = new UiXmlLoader(
			_themes,
			() => _session.Assets,
			() => _session.Content.Localization,
			() => _session.Content.Icons);
	}

	public void Dispose()
	{
		_session.Dispose();
	}

	private sealed class TestLocMod : Mod
	{
		public override ModInfo ModInfo { get; } = new("base", new Version(1, 0, 0));
	}

	[Fact]
	public void ClearDetachesAllChildrenWithoutThrowing()
	{
		var root = new UiRoot();
		var a = new UiElement();
		var b = new UiElement();
		root.Add(a, b);

		root.Clear();

		Assert.Empty(root.Children);
		Assert.Null(a.Parent);
		Assert.Null(b.Parent);
	}

	[Fact]
	public void ThemeResolvePathReturnsEmptyForBlankStrings()
	{
		Assert.Equal(UPath.Empty, _testTheme.ResolvePath(string.Empty));
		Assert.Equal(UPath.Empty, _testTheme.ResolvePath("   "));
		Assert.Equal(new UPath("/assets/client/Textures/Ui/normal#panel"), _testTheme.ResolvePath("#panel"));
		Assert.Equal(new UPath("/custom/tex"), _testTheme.ResolvePath("/custom/tex"));
	}

	[Fact]
	public void TextureButtonFallsBackToNormalTextureWhenStateTextureIsEmpty()
	{
		var button = new TextureButton { NormalTexture = "/normal" };
		button.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(100, 40));

		var root = new UiRoot();
		root.Add(button);
		root.Resize(new Vector2(800, 600));

		root.UpdatePointer(new PointerInput(new Vector2(50, 20), false, false, false));
		Assert.True(button.IsHovered);

		var resolve = typeof(TextureButton).GetMethod(
			"ResolveTexture",
			System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
		Assert.Equal("/normal", ((UPath?)resolve.Invoke(button, null))?.FullName);

		button.Enabled = false;
		Assert.Equal("/normal", ((UPath?)resolve.Invoke(button, null))?.FullName);
	}

	[Fact]
	public void LinearLayoutFitContentMeasuresChildrenSpacingAndPadding()
	{
		var layout = new LinearLayout(LayoutDirection.Vertical)
		{
			Spacing = 8f,
			FitContent = true,
		};
		layout.SetPadding(10f, 6f, 12f, 4f);
		layout.SetAligned(HorizontalAlignment.Left, VerticalAlignment.Bottom, margin: new Vector2(20f, 30f));

		var first = new ColoredButton();
		first.SetSize(new Vector2(160f, 40f));
		var second = new ColoredButton();
		second.SetSize(new Vector2(180f, 50f));
		layout.Add(first, second);

		var root = new UiRoot();
		root.Add(layout);
		root.Resize(new Vector2(1280f, 720f));

		// Width = 180 + 10 + 12 = 202; Height = 40 + 50 + 8 + 6 + 4 = 108
		Assert.Equal(new RectangleF(20f, 720f - 30f - 108f, 202f, 108f), layout.Bounds);
		Assert.Equal(new RectangleF(30f, 720f - 30f - 108f + 6f, 160f, 40f), first.Bounds);
		Assert.Equal(new RectangleF(30f, 720f - 30f - 108f + 6f + 48f, 180f, 50f), second.Bounds);
	}

	[Fact]
	public void XmlLoadsWidgetsStylesLocalizationAndBindings()
	{
		const string xml = """
			<Ui theme="default">
				<Panel name="bg" stretch="0">
					<ColorRect name="shade" color="#11223380" blockPointer="true" anchor="0,0" pos="10,20" size="100,50" />
					<Label name="title" text="@game-title" fontSize="48" color="Black" outline="4,White" textAlign="Right" />
					<Label name="escaped" text="@@literal" fontSize="16" />
					<RichText name="rich" text="[b]Hello[/b]" fontSize="18" color="Yellow" autoWrap="true" />
					<HStack name="row" spacing="6" padding="4,2" fitContent="true">
						<TextureButton name="btn1" text="@single" size="120,40" fontSize="20" textColor="White" onClick="play" />
						<ColoredButton name="btn2" size="80,40" fill="#224466" border="Cyan" borderThickness="2">OK</ColoredButton>
					</HStack>
				</Panel>
			</Ui>
			""";

		var clicks = 0;
		var bindings = new UiBindings().OnClick("play", () => clicks++);

		var root = _loader.LoadFromXml(xml, bindings);
		root.Resize(new Vector2(1280f, 720f));

		var bg = Assert.IsType<Panel>(root.Find("bg"));
		Assert.Equal(new RectangleF(0, 0, 1280, 720), bg.Bounds);
		Assert.Equal(new UPath("/assets/client/Textures/Ui/normal#panel"), bg.Texture);

		var shade = Assert.IsType<ColorRect>(root.Find("shade"));
		Assert.Equal(new ColorF(0x11, 0x22, 0x33, 0x80), shade.Color);
		Assert.True(shade.BlockPointer);
		Assert.Equal(new RectangleF(10, 20, 100, 50), shade.Bounds);

		var title = Assert.IsType<Label>(root.Find("title"));
		Assert.Equal("Edge of Plain", title.Text);
		Assert.Equal(48, title.TextSize);
		Assert.Equal(ColorF.Black, title.TextColor);
		Assert.Equal(new TextOutline(4f, ColorF.White), title.Outline);
		Assert.Equal(TextAlignment.Right, title.TextAlignment);

		Assert.Equal("@literal", root.Find<Label>("escaped")!.Text);

		var rich = Assert.IsType<RichTextLabel>(root.Find("rich"));
		Assert.Equal("[b]Hello[/b]", rich.Text);
		Assert.Equal(ColorF.Yellow, rich.DefaultColor);
		Assert.True(rich.AutoWrap);

		var row = Assert.IsType<LinearLayout>(root.Find("row"));
		Assert.Equal(LayoutDirection.Horizontal, row.Direction);
		Assert.Equal(6f, row.Spacing);
		Assert.Equal(4f, row.PaddingLeft);
		Assert.Equal(2f, row.PaddingTop);
		Assert.True(row.FitContent);

		var btn1 = Assert.IsType<TextureButton>(root.Find("btn1"));
		Assert.Equal("Singleplayer", btn1.Text.Text);
		Assert.Equal(new Vector2(120, 40), btn1.Size);

		root.UpdatePointer(new PointerInput(new Vector2(20, 20), true, true, false));
		root.UpdatePointer(new PointerInput(new Vector2(20, 20), false, false, true));
		Assert.Equal(1, clicks);

		var btn2 = Assert.IsType<ColoredButton>(root.Find("btn2"));
		Assert.Equal("OK", btn2.Text.Text);
		Assert.Equal(new ColorF(0x22, 0x44, 0x66, 255), btn2.Fill);
		Assert.Equal(ColorF.Cyan, btn2.Border);
		Assert.Equal(2f, btn2.BorderThickness);
	}

	[Fact]
	public void EmbeddedMainMenuXmlLoadsCleanly()
	{
		var xml = ClientAssets.Resources.ReadAllText(new UPath("/UI/mainMenu.ui.xml"));
		var root = _loader.LoadFromXml(xml);
		root.Resize(new Vector2(1280f, 720f));

		Assert.NotNull(root.Find<Label>("title"));
		Assert.Equal("Edge of Plain", root.Find<Label>("title")!.Text);

		var menu = Assert.IsType<LinearLayout>(root.Find("menu"));
		Assert.Equal(5, menu.Children.Count);
		// 5 buttons * 70 + 4 gaps * 8 = 382
		Assert.Equal(new RectangleF(128f, 720f - 128f - 382f, 160f, 382f), menu.Bounds);

		Assert.NotNull(root.Find<TextureButton>("single"));
		Assert.NotNull(root.Find<TextureButton>("multiplayer"));
		Assert.NotNull(root.Find<TextureButton>("options"));
		Assert.NotNull(root.Find<TextureButton>("mods"));
		Assert.NotNull(root.Find<TextureButton>("exit"));
	}

	[Fact]
	public void UnknownTagOrAttributeThrowsWithLineInfo()
	{
		var badTag = Assert.Throws<FormatException>(() => _loader.LoadFromXml("<Ui>\n  <BogusWidget />\n</Ui>"));
		Assert.Contains("Line 2", badTag.Message);
		Assert.Contains("BogusWidget", badTag.Message);

		var badAttr = Assert.Throws<FormatException>(() => _loader.LoadFromXml("<Ui>\n  <Label nope=\"1\" />\n</Ui>"));
		Assert.Contains("Line 2", badAttr.Message);
		Assert.Contains("nope", badAttr.Message);
	}

	[Fact]
	public void NineSliceAttributeParsesStretchAndTileModes()
	{
		const string xml = """
			<Panel nineSlice="0,0,64,64,12,12,12,12,tile" />
			""";

		var root = _loader.LoadFromXml(xml);
		var panel = Assert.IsType<Panel>(root.Children[0]);
		Assert.Equal(new NineSlice(new Rectangle(0, 0, 64, 64), 12, 12, 12, 12, NineSliceMode.Tile), panel.NineSlice);
	}

	private enum ProbeMode { Off, Fast, Slow }

	private readonly record struct CustomPair(int A, int B);

	private sealed class AutoBoundWidget : UiElement
	{
		public int Count { get; set; }
		public float Ratio { get; set; }
		public bool Checked { get; set; }
		public ProbeMode Mode { get; set; }
		public string Caption { get; set; } = string.Empty;
		public ColorF Accent { get; set; }
		public Vector2 Extra { get; set; }
		public UPath Icon { get; set; }
		public NineSlice? Frame { get; set; }
		public CustomPair Pair { get; set; }
	}

	private sealed class HookedWidget : UiElement
	{
		public int Min { get; set; }
		public int Max { get; set; }
		public string Body { get; set; } = string.Empty;
		public float Step { get; set; }
	}

	[Fact]
	public void CustomWidgetBindsPropertiesAutomaticallyViaReflection()
	{
		_loader.RegisterWidget("AutoBoundWidget", _ => new AutoBoundWidget());
		_loader.RegisterValueConverter(static (raw, _) =>
		{
			var parts = raw.Split(':');
			return new CustomPair(UiXmlParsers.ParseInt(parts[0], "pair"), UiXmlParsers.ParseInt(parts[1], "pair"));
		});

		const string xml = """
			<Ui theme="default">
				<AutoBoundWidget name="probe"
				                 count="7"
				                 ratio="0.75"
				                 checked="true"
				                 mode="fast"
				                 caption="@single"
				                 accent="TianyiBlue"
				                 extra="4,9"
				                 icon="#button"
				                 frame="none"
				                 pair="12:34" />
			</Ui>
			""";

		var root = _loader.LoadFromXml(xml);
		var widget = Assert.IsType<AutoBoundWidget>(root.Find("probe"));
		Assert.Equal("probe", widget.Name);
		Assert.Equal(7, widget.Count);
		Assert.Equal(0.75f, widget.Ratio);
		Assert.True(widget.Checked);
		Assert.Equal(ProbeMode.Fast, widget.Mode);
		Assert.Equal("Singleplayer", widget.Caption);
		Assert.Equal(ColorF.TianyiBlue, widget.Accent);
		Assert.Equal(new Vector2(4f, 9f), widget.Extra);
		Assert.Equal(new UPath("/assets/client/Textures/Ui/normal#button"), widget.Icon);
		Assert.Null(widget.Frame);
		Assert.Equal(new CustomPair(12, 34), widget.Pair);
	}

	[Fact]
	public void CustomWidgetCombinesAttributeBinderWithReflection()
	{
		_loader.RegisterWidget("HookedWidget", _ => new HookedWidget());
		_loader.RegisterAttributeBinder<HookedWidget>(
			static (w, name, value, _) =>
			{
				if (!name.Equals("range", StringComparison.OrdinalIgnoreCase)) return false;
				var parts = value.Split(',');
				w.Min = UiXmlParsers.ParseInt(parts[0], name);
				w.Max = UiXmlParsers.ParseInt(parts[1], name);
				return true;
			},
			static (w, text, ctx) =>
			{
				w.Body = ctx.ResolveText(text);
				return true;
			});

		const string xml = """
			<HookedWidget range="5,25" step="2.5">@exit</HookedWidget>
			""";

		var root = _loader.LoadFromXml(xml);
		var widget = Assert.IsType<HookedWidget>(root.Children[0]);
		Assert.Equal(5, widget.Min);
		Assert.Equal(25, widget.Max);
		Assert.Equal(2.5f, widget.Step);
		Assert.Equal("Exit", widget.Body);
	}

	[Fact]
	public void MainMenuExitButtonClosesWindow()
	{
		var window = new FakeGameWindow();
		var bindings = new UiBindings().OnClick("exit", window.Close);
		var xml = ClientAssets.Resources.ReadAllText(new UPath("/UI/mainMenu.ui.xml"));
		var root = _loader.LoadFromXml(xml, bindings);
		root.Resize(new Vector2(1280f, 720f));

		var exit = Assert.IsType<TextureButton>(root.Find("exit"));
		var center = new Vector2(exit.Bounds.X + exit.Bounds.Width / 2f, exit.Bounds.Y + exit.Bounds.Height / 2f);

		root.UpdatePointer(new PointerInput(center, true, true, false));
		root.UpdatePointer(new PointerInput(center, false, false, true));

		Assert.False(window.IsOpen);
	}

	[Fact]
	public void XmlSupportsPointerBlockModeUnhandledAndAutoCenteredHStack()
	{
		const string xml = """
			<Ui>
				<ColorRect name="backdrop" stretch="0" pointerBlockMode="Unhandled">
					<HStack name="row" align="Center,Center">
						<ColoredButton name="a" size="160,160" />
						<ColoredButton name="b" size="160,160" />
					</HStack>
				</ColorRect>
			</Ui>
			""";

		var root = _loader.LoadFromXml(xml);
		root.Resize(new Vector2(1280f, 720f));

		var backdrop = Assert.IsType<ColorRect>(root.Find("backdrop"));
		Assert.Equal(PointerBlockMode.Unhandled, backdrop.PointerBlockMode);
		Assert.True(backdrop.BlockPointer);

		var row = Assert.IsType<LinearLayout>(root.Find("row"));
		var a = Assert.IsType<ColoredButton>(root.Find("a"));
		var b = Assert.IsType<ColoredButton>(root.Find("b"));

		Assert.Equal(new RectangleF(476f, 280f, 328f, 160f), row.Bounds);
		Assert.Equal(new RectangleF(476f, 280f, 160f, 160f), a.Bounds);
		Assert.Equal(new RectangleF(644f, 280f, 160f, 160f), b.Bounds);
	}

	[Fact]
	public void AlignedLinearLayoutWithExplicitSizeKeepsRequestedSize()
	{
		const string xml = """
			<Ui>
				<HStack name="row" align="Center,Center" size="400,200">
					<ColoredButton size="100,50" />
				</HStack>
			</Ui>
			""";

		var root = _loader.LoadFromXml(xml);
		root.Resize(new Vector2(1280f, 720f));

		var row = Assert.IsType<LinearLayout>(root.Find("row"));
		Assert.Equal(new RectangleF(440f, 260f, 400f, 200f), row.Bounds);
	}

	[Fact]
	public void XmlBindsTooltipAttributeWithLocalizationAndAppliesThemeTooltip()
	{
		var tooltipSlice = new NineSlice(new Rectangle(204, 68, 64, 64), 16, 16, 16, 16);
		_testTheme
			.SetTexture(UiThemeKeys.Textures.Tooltip, "#tooltip")
			.SetNineSlice(UiThemeKeys.NineSlices.Tooltip, tooltipSlice);

		const string xml = """
			<Ui theme="default">
				<ColoredButton name="btn" size="120,40" tooltip="@single" />
			</Ui>
			""";

		var root = _loader.LoadFromXml(xml);
		var button = Assert.IsType<ColoredButton>(root.Find("btn"));

		Assert.Equal("Singleplayer", button.Tooltip);
		Assert.Equal(new UPath("/assets/client/Textures/Ui/normal#tooltip"), root.TooltipOverlay.BackgroundTexture);
		Assert.Equal(tooltipSlice, root.TooltipOverlay.BackgroundNineSlice);
	}
}
