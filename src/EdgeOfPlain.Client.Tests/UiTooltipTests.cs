using System;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Time;
using FixedMathSharp;
using SFML.System;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class UiTooltipTests : IDisposable
{
	private readonly UiFonts _fonts = new();
	private readonly FakeRenderTarget _target = new() { Size = new Vector2u(640, 480) };
	private readonly FakeUiSurface _ui = new(new Vector2u(640, 480));
	private readonly FakeGameWindow _window = new();
	private readonly ClientContext _client;
	private readonly SpriteBatch _batch;
	private readonly RecordingSpriteBatch _recording;

	public UiTooltipTests()
	{
		_client = new ClientContext(_window, _fonts, _target, _ui);
		_batch = new SpriteBatch(_target, _client.Assets, _fonts);
		_recording = new RecordingSpriteBatch(_batch);
	}

	public void Dispose()
	{
		_batch.Dispose();
		_client.Dispose();
		_fonts.Dispose();
	}

	[Fact]
	public void TooltipShowsRichTextAfterDelayAndRendersAboveBackground()
	{
		var root = new UiRoot();
		root.TooltipOverlay.DelaySeconds = 0.5f;

		var button = new ColoredButton
		{
			Tooltip = "Hello [red]World[/]<icon>",
		};
		button.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(120f, 60f));
		root.Add(button);
		root.Resize(new Vector2(640f, 480f));

		root.UpdatePointer(new PointerInput(new Vector2(80f, 70f), false, false, false));
		Assert.False(root.TooltipOverlay.IsVisible);

		root.UpdateTooltip(0.3f);
		Assert.False(root.TooltipOverlay.IsVisible);
		root.Draw(_recording);
		Assert.Empty(_recording.Texts);

		root.UpdateTooltip(0.25f);
		Assert.True(root.TooltipOverlay.IsVisible);
		Assert.Equal("Hello [red]World[/]<icon>", root.TooltipOverlay.ActiveText);

		_recording.Draws.Clear();
		_recording.Texts.Clear();
		root.Draw(_recording);

		var expectedBgLayer = (uint)root.TooltipOverlay.Layer;
		var expectedContentLayer = expectedBgLayer + 1;

		Assert.Equal(2, _recording.Texts.Count);
		Assert.Equal(("Hello ", ColorF.White, expectedContentLayer),
			(_recording.Texts[0].Content, _recording.Texts[0].Color, _recording.Texts[0].Layer));
		Assert.Equal(("World", ColorF.Red, expectedContentLayer),
			(_recording.Texts[1].Content, _recording.Texts[1].Color, _recording.Texts[1].Layer));

		Assert.Contains(_recording.Draws, d => d.Metadata.Layer == expectedBgLayer);
		Assert.Contains(_recording.Draws, d =>
			d.Metadata.Layer == expectedContentLayer && d.Metadata.Color == ColorF.Red);
	}

	[Fact]
	public void TooltipHidesImmediatelyWhenPointerMovesAndRestartsDelay()
	{
		var root = new UiRoot();
		root.TooltipOverlay.DelaySeconds = 0.5f;

		var element = new UiElement { Tooltip = "Stay still" };
		element.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(200f, 100f));
		root.Add(element);
		root.Resize(new Vector2(640f, 480f));

		root.UpdatePointer(new PointerInput(new Vector2(100f, 80f), false, false, false));
		root.UpdateTooltip(0.6f);
		Assert.True(root.TooltipOverlay.IsVisible);

		// Moving even 1px inside the same element hides it immediately.
		root.UpdatePointer(new PointerInput(new Vector2(101f, 80f), false, false, false));
		Assert.False(root.TooltipOverlay.IsVisible);
		Assert.Null(root.TooltipOverlay.ActiveText);

		root.UpdateTooltip(0.4f);
		Assert.False(root.TooltipOverlay.IsVisible);

		root.UpdateTooltip(0.2f);
		Assert.True(root.TooltipOverlay.IsVisible);
	}

	[Fact]
	public void TooltipWorksOnDisabledButtonAndThroughNonBlockingChildLabel()
	{
		var root = new UiRoot();
		root.TooltipOverlay.DelaySeconds = 0.2f;

		var button = new ColoredButton
		{
			Enabled = false,
			Text = { Text = "Locked" },
			Tooltip = "Coming soon",
		};
		button.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(160f, 60f));
		root.Add(button);
		root.Resize(new Vector2(640f, 480f));

		root.UpdatePointer(new PointerInput(new Vector2(100f, 70f), false, false, false));
		root.UpdateTooltip(0.25f);

		Assert.False(button.IsHovered);
		Assert.True(root.TooltipOverlay.IsVisible);
		Assert.Equal("Coming soon", root.TooltipOverlay.ActiveText);
	}

	[Fact]
	public void BlockingOverlayWithoutTooltipSuppressesLowerTooltip()
	{
		var root = new UiRoot();
		root.TooltipOverlay.DelaySeconds = 0.1f;

		var lower = new ColoredButton { Tooltip = "Lower tooltip" };
		lower.SetAnchored(Vector2.Zero, new Vector2(40f, 40f), new Vector2(160f, 60f));

		var overlay = new ColorRect { PointerBlockMode = PointerBlockMode.Unhandled };
		overlay.SetStretch(Vector2.Zero);

		root.Add(lower, overlay);
		root.Resize(new Vector2(640f, 480f));

		root.UpdatePointer(new PointerInput(new Vector2(100f, 70f), false, false, false));
		root.UpdateTooltip(0.5f);

		Assert.False(root.TooltipOverlay.IsVisible);
		Assert.Null(root.TooltipOverlay.Target);
	}

	[Fact]
	public void TooltipClampsWithinViewportNearEdges()
	{
		var root = new UiRoot();
		root.TooltipOverlay.DelaySeconds = 0.1f;

		var element = new UiElement { Tooltip = "Near edge tooltip text" };
		element.SetStretch(Vector2.Zero);
		root.Add(element);
		root.Resize(new Vector2(320f, 200f));

		root.UpdatePointer(new PointerInput(new Vector2(315f, 195f), false, false, false));
		root.UpdateTooltip(0.2f);
		root.Draw(_recording);

		Assert.True(root.TooltipOverlay.IsVisible);
		Assert.True(root.TooltipOverlay.Bounds.Width > 0f);
		Assert.True(root.TooltipOverlay.Bounds.Height > 0f);
		Assert.True(root.TooltipOverlay.Bounds.Left >= 0f);
		Assert.True(root.TooltipOverlay.Bounds.Top >= 0f);
		Assert.True(root.TooltipOverlay.Bounds.Right <= 320f);
		Assert.True(root.TooltipOverlay.Bounds.Bottom <= 200f);
	}

	[Fact]
	public void UiSceneAdvancesTooltipAfterHandleInputAndResetsWhenObscured()
	{
		var scene = new TooltipTestScene(_client);
		scene.Prepare(new Vector2(640f, 480f), "Scene tooltip");

		var input = new InputState();
		input.BeginFrame();
		input.OnMouseMoved(100f, 100f);

		var frame = new RenderTime(1, Fixed64.Zero, (Fixed64)0.6, (Fixed64)0.6);

		scene.HandleInput(input);
		scene.Draw(frame);
		Assert.True(scene.TooltipVisible);

		// Draw without HandleInput (e.g. obscured by an overlay scene) resets tooltip.
		scene.Draw(frame);
		Assert.False(scene.TooltipVisible);
	}

	private sealed class TooltipTestScene(ClientContext client) : UiScene(client)
	{
		public bool TooltipVisible => Ui.TooltipOverlay.IsVisible;

		public void Prepare(Vector2 size, string tooltip)
		{
			Ui.Clear();
			Ui.TooltipOverlay.DelaySeconds = 0.5f;
			var element = new UiElement { Tooltip = tooltip };
			element.SetStretch(Vector2.Zero);
			Ui.Add(element);
			Ui.Resize(size);
		}
	}
}
