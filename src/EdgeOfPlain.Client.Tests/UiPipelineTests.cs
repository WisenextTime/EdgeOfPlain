using System;
using System.Collections.Generic;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using SFML.Graphics;
using SFML.System;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class UiPipelineTests : IDisposable
{
	private readonly UiFonts _fonts = new();
	private readonly FakeRenderTarget _target = new() { Size = new Vector2u(640, 480) };
	private readonly FakeUiSurface _ui = new(new Vector2u(640, 480));
	private readonly FakeGameWindow _window = new();
	private readonly ClientContext _client;

	public UiPipelineTests() => _client = new ClientContext(_window, _fonts, _target, _ui);

	public void Dispose()
	{
		_client.Dispose();
		_fonts.Dispose();
	}

	[Fact]
	public void UiSurfacePremultipliedAlphaUsesOneOverOneMinusSrcAlpha()
	{
		var blend = UiSurface.PremultipliedAlpha;

		Assert.Equal(BlendMode.Factor.One, blend.ColorSrcFactor);
		Assert.Equal(BlendMode.Factor.OneMinusSrcAlpha, blend.ColorDstFactor);
		Assert.Equal(BlendMode.Equation.Add, blend.ColorEquation);
		Assert.Equal(BlendMode.Factor.One, blend.AlphaSrcFactor);
		Assert.Equal(BlendMode.Factor.OneMinusSrcAlpha, blend.AlphaDstFactor);
		Assert.Equal(BlendMode.Equation.Add, blend.AlphaEquation);
	}

	[Fact]
	public void UiSceneDoesNotClearWindowByDefault()
	{
		var scene = new DefaultUiScene(_client);

		scene.Draw(default);

		Assert.Empty(_window.ClearCalls);
	}

	[Fact]
	public void UiSceneClearsWindowWhenClearColorIsOverridden()
	{
		var scene = new ClearingUiScene(_client);

		scene.Draw(default);

		Assert.Equal([ColorF.Blue], _window.ClearCalls);
	}

	[Fact]
	public void UiSceneInvokesOnUnhandledPointerWhenNoElementHandlesIt()
	{
		var scene = new RecordingUiScene(_client);
		scene.Prepare(new Vector2(640, 480));

		var input = new InputState();
		input.BeginFrame();
		input.OnMouseMoved(100f, 120f);
		input.OnMouseButtonDown(MouseButton.Left);

		var handled = scene.HandleInput(input);

		Assert.True(handled);
		var pointer = Assert.Single(scene.UnhandledPointers);
		Assert.Equal(new Vector2(100f, 120f), pointer.Position);
		Assert.True(pointer.IsDown);
		Assert.True(pointer.Pressed);
		Assert.False(pointer.Released);
	}

	[Fact]
	public void UiSceneSkipsOnUnhandledPointerWhenElementHandlesIt()
	{
		var scene = new RecordingUiScene(_client);
		var panel = new Panel { BlockPointer = true };
		panel.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 200f));
		scene.Prepare(new Vector2(640, 480), panel);

		var inside = new InputState();
		inside.BeginFrame();
		inside.OnMouseMoved(50f, 50f);
		inside.OnMouseButtonDown(MouseButton.Left);

		Assert.True(scene.HandleInput(inside));
		Assert.Empty(scene.UnhandledPointers);

		var outside = new InputState();
		outside.BeginFrame();
		outside.OnMouseMoved(300f, 300f);
		outside.OnMouseButtonDown(MouseButton.Left);

		Assert.True(scene.HandleInput(outside));
		var pointer = Assert.Single(scene.UnhandledPointers);
		Assert.Equal(new Vector2(300f, 300f), pointer.Position);
	}

	[Fact]
	public void UiSceneBlocksInputByDefaultAndAllowsPassThroughWhenDisabled()
	{
		var scene = new PassThroughUiScene(_client);
		scene.Prepare(new Vector2(640, 480));

		var input = new InputState();
		input.BeginFrame();
		input.OnMouseMoved(10f, 20f);
		input.OnMouseButtonDown(MouseButton.Left);

		Assert.False(scene.HandleInput(input));

		scene.ConsumeUnhandled = true;
		Assert.True(scene.HandleInput(input));
	}

	[Fact]
	public void PointerBlockModeUnhandledBlocksLowerUiAndEscalatesToScene()
	{
		var scene = new UnhandledShieldScene(_client);
		var lowerClicks = 0;
		var upperClicks = 0;

		var lowerButton = new ColoredButton();
		lowerButton.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(100f, 100f));
		lowerButton.Clicked += _ => lowerClicks++;

		var backdrop = new ColorRect { PointerBlockMode = PointerBlockMode.Unhandled };
		backdrop.SetStretch(Vector2.Zero);

		var upperButton = new ColoredButton();
		upperButton.SetAnchored(Vector2.Zero, new Vector2(300f, 40f), new Vector2(100f, 100f));
		upperButton.Clicked += _ => upperClicks++;
		backdrop.Add(upperButton);

		scene.Prepare(new Vector2(640f, 480f), lowerButton, backdrop);

		var pressBackdrop = new InputState();
		pressBackdrop.BeginFrame();
		pressBackdrop.OnMouseMoved(80f, 80f);
		pressBackdrop.OnMouseButtonDown(MouseButton.Left);

		Assert.True(scene.HandleInput(pressBackdrop));
		Assert.False(lowerButton.IsHovered);
		Assert.Equal(PointerResult.Unhandled, scene.LastResult);

		pressBackdrop.BeginFrame();
		pressBackdrop.OnMouseButtonUp(MouseButton.Left);

		Assert.True(scene.HandleInput(pressBackdrop));
		Assert.Equal(0, lowerClicks);
		Assert.Equal(2, scene.UnhandledPointers.Count);
		Assert.Equal(PointerResult.Unhandled, scene.LastResult);

		var pressUpper = new InputState();
		pressUpper.BeginFrame();
		pressUpper.OnMouseMoved(350f, 80f);
		pressUpper.OnMouseButtonDown(MouseButton.Left);

		Assert.True(scene.HandleInput(pressUpper));
		Assert.Equal(PointerResult.Handled, scene.LastResult);

		pressUpper.BeginFrame();
		pressUpper.OnMouseButtonUp(MouseButton.Left);

		Assert.True(scene.HandleInput(pressUpper));
		Assert.Equal(1, upperClicks);
		Assert.Equal(PointerResult.Handled, scene.LastResult);
		Assert.Equal(2, scene.UnhandledPointers.Count);
	}

	[Fact]
	public void DisabledButtonConsumesPointerOverUnhandledBackdropByDefault()
	{
		var scene = new UnhandledShieldScene(_client);
		var clicks = 0;

		var backdrop = new ColorRect { PointerBlockMode = PointerBlockMode.Unhandled };
		backdrop.SetStretch(Vector2.Zero);

		var disabledButton = new ColoredButton { Enabled = false };
		disabledButton.SetAnchored(Vector2.Zero, new Vector2(100f, 100f), new Vector2(120f, 60f));
		disabledButton.Clicked += _ => clicks++;
		backdrop.Add(disabledButton);

		scene.Prepare(new Vector2(640f, 480f), backdrop);

		var input = new InputState();
		input.BeginFrame();
		input.OnMouseMoved(150f, 130f);
		input.OnMouseButtonDown(MouseButton.Left);

		Assert.True(scene.HandleInput(input));
		Assert.Equal(PointerResult.Handled, scene.LastResult);
		Assert.False(disabledButton.IsHovered);
		Assert.False(disabledButton.IsPressed);
		Assert.Empty(scene.UnhandledPointers);

		input.BeginFrame();
		input.OnMouseButtonUp(MouseButton.Left);

		Assert.True(scene.HandleInput(input));
		Assert.Equal(PointerResult.Handled, scene.LastResult);
		Assert.Equal(0, clicks);
		Assert.Empty(scene.UnhandledPointers);
	}

	[Fact]
	public void DisabledButtonPreventsClickingLowerButton()
	{
		var root = new UiRoot();
		var lowerClicks = 0;

		var lower = new ColoredButton();
		lower.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(120f, 80f));
		lower.Clicked += _ => lowerClicks++;

		var disabledUpper = new ColoredButton { Enabled = false };
		disabledUpper.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(120f, 80f));

		root.Add(lower, disabledUpper);
		root.Resize(new Vector2(640f, 480f));

		root.UpdatePointer(new PointerInput(new Vector2(80f, 70f), true, true, false));
		Assert.Equal(PointerResult.Handled, root.LastPointerResult);
		Assert.False(lower.IsHovered);
		Assert.False(lower.IsPressed);

		root.UpdatePointer(new PointerInput(new Vector2(80f, 70f), false, false, true));
		Assert.Equal(0, lowerClicks);
	}

	[Fact]
	public void DisabledButtonRespectsExplicitPointerBlockMode()
	{
		var scene = new UnhandledShieldScene(_client);
		var lowerClicks = 0;

		var lower = new ColoredButton();
		lower.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(120f, 80f));
		lower.Clicked += _ => lowerClicks++;

		var passThroughButton = new ColoredButton
		{
			Enabled = false,
			PointerBlockMode = PointerBlockMode.None,
		};
		passThroughButton.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(120f, 80f));

		var unhandledButton = new ColoredButton
		{
			Enabled = false,
			PointerBlockMode = PointerBlockMode.Unhandled,
		};
		unhandledButton.SetAnchored(Vector2.Zero, new Vector2(240f, 40f), new Vector2(120f, 80f));

		scene.Prepare(new Vector2(640f, 480f), lower, passThroughButton, unhandledButton);

		var clickLower = new InputState();
		clickLower.BeginFrame();
		clickLower.OnMouseMoved(80f, 70f);
		clickLower.OnMouseButtonDown(MouseButton.Left);
		Assert.True(scene.HandleInput(clickLower));
		Assert.Equal(PointerResult.Handled, scene.LastResult);
		Assert.True(lower.IsPressed);

		clickLower.BeginFrame();
		clickLower.OnMouseButtonUp(MouseButton.Left);
		Assert.True(scene.HandleInput(clickLower));
		Assert.Equal(1, lowerClicks);

		var clickUnhandled = new InputState();
		clickUnhandled.BeginFrame();
		clickUnhandled.OnMouseMoved(280f, 70f);
		clickUnhandled.OnMouseButtonDown(MouseButton.Left);
		Assert.True(scene.HandleInput(clickUnhandled));
		Assert.Equal(PointerResult.Unhandled, scene.LastResult);
		Assert.Single(scene.UnhandledPointers);
	}

	[Fact]
	public void DisablingButtonMidPressReleasesCaptureWithoutClicking()
	{
		var root = new UiRoot();
		var clicks = 0;

		var button = new ColoredButton();
		button.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(120f, 80f));
		button.Clicked += _ => clicks++;

		root.Add(button);
		root.Resize(new Vector2(640f, 480f));

		root.UpdatePointer(new PointerInput(new Vector2(80f, 70f), true, true, false));
		Assert.True(button.IsPressed);

		button.Enabled = false;
		root.UpdatePointer(new PointerInput(new Vector2(80f, 70f), false, false, true));

		Assert.False(button.IsPressed);
		Assert.False(button.IsHovered);
		Assert.Equal(PointerResult.Handled, root.LastPointerResult);
		Assert.Equal(0, clicks);
	}

	[Theory]
	[InlineData("<Ui><UnknownWidget/></Ui>")]
	[InlineData("<Ui><Panel bogus=\"1\"/></Ui>")]
	[InlineData("<Ui><ColoredButton text=\"Go\" fontSize=\"notAnInt\"/></Ui>")]
	public void UiXmlLoaderPreservesExistingTreeWhenReloadFails(string invalidXml)
	{
		var root = new UiRoot();
		var bindings = new UiBindings();
		var clicked = 0;
		bindings.OnClick("ok", () => clicked++);

		_client.UiXml.LoadInto(
			root,
			"<Ui><ColoredButton name=\"existing\" text=\"Stay\" onClick=\"ok\"/></Ui>",
			bindings);

		var original = Assert.Single(root.Children);
		Assert.Equal("existing", original.Name);

		var ex = Assert.Throws<FormatException>(() => _client.UiXml.LoadInto(root, invalidXml, bindings));
		Assert.Contains("Line ", ex.Message);
		Assert.Same(original, Assert.Single(root.Children));
		Assert.Equal(0, clicked);
	}

	[Fact]
	public void UiSceneReloadPreservesPreviousTreeAndBindingsOnFailure()
	{
		var scene = new AtomicReloadUiScene(_client);
		scene.Enter(new EdgeOfPlain.Core.Framework.Scenes.SceneContext(_window, new EdgeOfPlain.Core.Framework.Scenes.SceneManager(new Core.Framework.Events.EventBus())));

		var originalButton = scene.CurrentButton;
		Assert.NotNull(originalButton);
		var originalBindings = scene.CurrentBindings;

		scene.NextXml = "<Ui><ColoredButton text=\"Bad\" fontSize=\"invalid\"/></Ui>";
		Assert.Throws<FormatException>(scene.TriggerReload);

		Assert.Same(originalButton, scene.CurrentButton);
		Assert.Same(originalBindings, scene.CurrentBindings);
		scene.Exit();
	}

	private sealed class AtomicReloadUiScene(ClientContext client) : UiScene(client)
	{
		public string NextXml { get; set; } = "<Ui><ColoredButton name=\"ok\" text=\"OK\" onClick=\"ping\"/></Ui>";
		public UiElement? CurrentButton => Ui.Children.Count > 0 ? Ui.Children[0] : null;
		public UiBindings CurrentBindings => Bindings;

		protected override void ConfigureBindings(UiBindings bindings)
			=> bindings.OnClick("ping", static () => { });

		protected override void BuildUi(UiRoot ui)
			=> Client.UiXml.LoadInto(ui, NextXml, Bindings);

		public void TriggerReload()
		{
			var nextBindings = new UiBindings();
			ConfigureBindings(nextBindings);
			Client.UiXml.LoadInto(Ui, NextXml, nextBindings);
		}
	}

	private sealed class DefaultUiScene(ClientContext client) : UiScene(client);

	private sealed class ClearingUiScene(ClientContext client) : UiScene(client)
	{
		protected override ColorF? ClearColor => ColorF.Blue;
	}

	private sealed class RecordingUiScene(ClientContext client) : UiScene(client)
	{
		public List<PointerInput> UnhandledPointers { get; } = [];

		public void Prepare(Vector2 size, params UiElement[] children)
		{
			Ui.Clear();
			foreach (var child in children) Ui.Add(child);
			Ui.Resize(size);
		}

		protected override bool OnUnhandledPointer(in PointerInput pointer)
		{
			UnhandledPointers.Add(pointer);
			return false;
		}
	}

	private sealed class PassThroughUiScene(ClientContext client) : UiScene(client)
	{
		public bool ConsumeUnhandled { get; set; }

		protected override bool BlocksInput => false;

		public void Prepare(Vector2 size) => Ui.Resize(size);

		protected override bool OnUnhandledPointer(in PointerInput pointer) => ConsumeUnhandled;
	}

	private sealed class UnhandledShieldScene(ClientContext client) : UiScene(client)
	{
		public List<PointerInput> UnhandledPointers { get; } = [];

		public PointerResult LastResult => Ui.LastPointerResult;

		protected override bool BlocksInput => false;

		public void Prepare(Vector2 size, params UiElement[] children)
		{
			Ui.Clear();
			foreach (var child in children) Ui.Add(child);
			Ui.Resize(size);
		}

		protected override bool OnUnhandledPointer(in PointerInput pointer)
		{
			UnhandledPointers.Add(pointer);
			return false;
		}
	}
}
