using System;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Layouts;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Framework.Input;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class UiLayoutTests
{
	private static ColoredButton AnchoredButton()
	{
		var button = new ColoredButton { Text = { Text = "+" } };
		button.SetAnchored(new Vector2(1f, 1f), new Vector2(-16f, -16f), new Vector2(52f, 52f), new Vector2(1f, 1f));

		return button;
	}

	[Fact]
	public void FixedTopLeftElementKeepsOffsetPosition()
	{
		var element = new UiElement();
		element.SetAnchored(Vector2.Zero, new Vector2(12f, 20f), new Vector2(100f, 40f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(12f, 20f, 100f, 40f), element.Bounds);
	}

	[Fact]
	public void BottomRightAnchorFollowsViewportWidth()
	{
		var root = new UiRoot();
		var button = AnchoredButton();
		root.Add(button);

		root.Resize(new Vector2(800f, 600f));
		Assert.Equal(new RectangleF(732f, 532f, 52f, 52f), button.Bounds);

		root.Resize(new Vector2(1024f, 768f));
		Assert.Equal(new RectangleF(956f, 700f, 52f, 52f), button.Bounds);
	}

	[Fact]
	public void CenterAnchorWithPivotCentersElement()
	{
		var element = new UiElement();
		element.SetAnchored(new Vector2(0.5f, 0.5f), Vector2.Zero, new Vector2(200f, 80f), new Vector2(0.5f, 0.5f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(300f, 260f, 200f, 80f), element.Bounds);
	}

	[Fact]
	public void StretchAnchorsFillViewportWithMargin()
	{
		var element = new UiElement();
		element.SetStretch(new Vector2(10f, 20f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(10f, 20f, 780f, 560f), element.Bounds);
	}

	[Fact]
	public void AlignedElementsSitOnTheRequestedCornerWithInwardMargin()
	{
		var topLeft = new UiElement();
		topLeft.SetAligned(HorizontalAlignment.Left, VerticalAlignment.Top, new Vector2(100f, 40f),
			new Vector2(12f, 20f));

		var bottomRight = new UiElement();
		bottomRight.SetAligned(HorizontalAlignment.Right, VerticalAlignment.Bottom, new Vector2(52f, 52f),
			new Vector2(16f, 16f));

		var root = new UiRoot();
		root.Add(topLeft);
		root.Add(bottomRight);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(12f, 20f, 100f, 40f), topLeft.Bounds);
		Assert.Equal(new RectangleF(732f, 532f, 52f, 52f), bottomRight.Bounds);
	}

	[Fact]
	public void CenterAlignmentPlacesElementInTheMiddleOfItsParent()
	{
		var element = new UiElement();
		element.SetAligned(HorizontalAlignment.Center, VerticalAlignment.Center, new Vector2(200f, 80f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(300f, 260f, 200f, 80f), element.Bounds);
	}

	[Fact]
	public void CenterAlignmentCanBeNudgedWithMargin()
	{
		var element = new UiElement();
		element.SetAligned(HorizontalAlignment.Center, VerticalAlignment.Center, new Vector2(200f, 80f),
			new Vector2(10f, -20f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(310f, 240f, 200f, 80f), element.Bounds);
	}

	[Fact]
	public void AlignmentIsRelativeToParentBounds()
	{
		var panel = new UiElement();
		panel.SetAnchored(Vector2.Zero, new Vector2(100f, 100f), new Vector2(200f, 120f));

		var child = new UiElement();
		child.SetAligned(HorizontalAlignment.Center, VerticalAlignment.Center, new Vector2(40f, 30f));
		panel.Add(child);

		var root = new UiRoot();
		root.Add(panel);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(180f, 145f, 40f, 30f), child.Bounds);
	}

	[Fact]
	public void CenterAlignmentFollowsViewportResize()
	{
		var element = new UiElement();
		element.SetAligned(HorizontalAlignment.Center, VerticalAlignment.Center, new Vector2(200f, 80f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));
		Assert.Equal(new RectangleF(300f, 260f, 200f, 80f), element.Bounds);

		root.Resize(new Vector2(1024f, 768f));
		Assert.Equal(new RectangleF(412f, 344f, 200f, 80f), element.Bounds);
	}

	[Fact]
	public void InvalidAlignmentIsRejected()
	{
		var element = new UiElement();

		Assert.Throws<ArgumentOutOfRangeException>(() =>
			element.SetAligned((HorizontalAlignment)7, VerticalAlignment.Top, Vector2.Zero));
		Assert.Throws<ArgumentOutOfRangeException>(() =>
			element.SetAligned(HorizontalAlignment.Left, (VerticalAlignment)7, Vector2.Zero));
	}

	[Fact]
	public void AlignedElementWithoutContentSizeKeepsItsCurrentSize()
	{
		var element = new UiElement();
		element.SetAnchored(Vector2.Zero, new Vector2(100f, 40f), new Vector2(50f, 30f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		element.SetAligned(HorizontalAlignment.Right, VerticalAlignment.Center, margin: new Vector2(10f, 0f));

		Assert.Equal(new RectangleF(740f, 285f, 50f, 30f), element.Bounds);
	}

	[Fact]
	public void ChildAnchorsAreRelativeToParentBounds()
	{
		var panel = new UiElement();
		panel.SetAnchored(new Vector2(0f, 0f), new Vector2(100f, 100f), new Vector2(200f, 120f));

		var child = new UiElement();
		child.SetAnchored(new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(40f, 30f), new Vector2(1f, 1f));

		panel.Add(child);

		var root = new UiRoot();
		root.Add(panel);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(100f, 100f, 200f, 120f), panel.Bounds);
		Assert.Equal(new RectangleF(252f, 182f, 40f, 30f), child.Bounds);
	}

	[Fact]
	public void HiddenElementDoesNotGetLaidOut()
	{
		var element = new UiElement { Visible = false };
		element.SetAnchored(Vector2.Zero, new Vector2(10f, 10f), new Vector2(50f, 50f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(400f, 300f));

		Assert.Equal(RectangleF.Empty, element.Bounds);
	}

	[Fact]
	public void ButtonRaisesClickWhenPressedInside()
	{
		var root = new UiRoot();
		var button = AnchoredButton();
		var clicks = 0;
		button.Clicked += _ => clicks++;
		root.Add(button);
		root.Resize(new Vector2(800f, 600f));

		var inside = new Vector2(760f, 560f);

		root.UpdatePointer(Pointer(inside, true, true, false));
		Assert.True(button.IsPressed);

		root.UpdatePointer(Pointer(inside, false, false, true));
		Assert.False(button.IsPressed);

		Assert.Equal(1, clicks);
	}

	[Fact]
	public void ButtonDoesNotClickWhenReleasedOutside()
	{
		var root = new UiRoot();
		var button = AnchoredButton();
		var clicks = 0;
		button.Clicked += _ => clicks++;
		root.Add(button);
		root.Resize(new Vector2(800f, 600f));

		root.UpdatePointer(Pointer(new Vector2(760f, 560f), true, true, false));
		root.UpdatePointer(Pointer(new Vector2(10f, 10f), false, false, true));

		Assert.Equal(0, clicks);
		Assert.False(button.IsPressed);
	}

	[Fact]
	public void HoverTracksPointerAndHidesWhenPointerLeaves()
	{
		var root = new UiRoot();
		var button = AnchoredButton();
		root.Add(button);
		root.Resize(new Vector2(800f, 600f));

		root.UpdatePointer(Pointer(new Vector2(760f, 560f), false, false, false));
		Assert.True(button.IsHovered);
		Assert.True(root.PointerOverUi);

		root.UpdatePointer(Pointer(new Vector2(20f, 20f), false, false, false));
		Assert.False(button.IsHovered);
		Assert.False(root.PointerOverUi);
	}

	[Fact]
	public void RootAcceptsInputState()
	{
		var root = new UiRoot();
		var button = AnchoredButton();
		var clicks = 0;
		button.Clicked += _ => clicks++;
		root.Add(button);
		root.Resize(new Vector2(800f, 600f));

		var input = new InputState();
		input.OnMouseMoved(760f, 560f);
		input.BeginFrame();
		input.OnMouseButtonDown(MouseButton.Left);
		root.Update(input);

		input.BeginFrame();
		input.OnMouseButtonUp(MouseButton.Left);
		root.Update(input);

		Assert.Equal(1, clicks);
	}

	[Fact]
	public void HorizontalLinearLayoutArrangesChildrenWithSpacingAndPadding()
	{
		var layout = new LinearLayout
		{
			Direction = LayoutDirection.Horizontal,
			Spacing = 10f,
			PaddingLeft = 5f,
			PaddingTop = 7f,
		};
		layout.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(300f, 100f));

		var first = FixedButton(new Vector2(40f, 20f));
		var second = FixedButton(new Vector2(60f, 30f));
		layout.Add(first);
		layout.Add(second);

		var root = new UiRoot();
		root.Add(layout);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(5f, 7f, 40f, 20f), first.Bounds);
		Assert.Equal(new RectangleF(55f, 7f, 60f, 30f), second.Bounds);
	}

	[Fact]
	public void VerticalLinearLayoutCentersChildrenOnCrossAxis()
	{
		var layout = new LinearLayout
		{
			Direction = LayoutDirection.Vertical,
			Spacing = 4f,
			CrossAxisAlignment = CrossAxisAlignment.Center,
		};
		layout.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 120f));

		var first = FixedButton(new Vector2(40f, 20f));
		var second = FixedButton(new Vector2(80f, 20f));
		layout.Add(first);
		layout.Add(second);

		var root = new UiRoot();
		root.Add(layout);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(80f, 0f, 40f, 20f), first.Bounds);
		Assert.Equal(new RectangleF(60f, 24f, 80f, 20f), second.Bounds);
	}

	[Fact]
	public void SpaceBetweenLayoutPushesChildrenApart()
	{
		var layout = new LinearLayout
		{
			Direction = LayoutDirection.Horizontal,
			MainAxisAlignment = MainAxisAlignment.SpaceBetween,
		};
		layout.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(200f, 50f));

		var first = FixedButton(new Vector2(20f, 20f));
		var second = FixedButton(new Vector2(20f, 20f));
		layout.Add(first);
		layout.Add(second);

		var root = new UiRoot();
		root.Add(layout);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(0f, 0f, 20f, 20f), first.Bounds);
		Assert.Equal(new RectangleF(180f, 0f, 20f, 20f), second.Bounds);
	}

	[Fact]
	public void StretchCrossAxisAlignmentFillsContentHeight()
	{
		var layout = new LinearLayout
		{
			Direction = LayoutDirection.Horizontal,
			CrossAxisAlignment = CrossAxisAlignment.Stretch,
			PaddingTop = 10f,
			PaddingBottom = 10f,
		};
		layout.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(100f, 100f));

		var button = FixedButton(new Vector2(20f, 20f));
		layout.Add(button);

		var root = new UiRoot();
		root.Add(layout);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(0f, 10f, 20f, 80f), button.Bounds);
	}

	[Fact]
	public void ButtonLaysOutItsTextToFillTheButton()
	{
		var root = new UiRoot();
		var button = AnchoredButton();
		root.Add(button);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(button.Bounds, button.Text.Bounds);
		Assert.Equal(button.Layer, button.Text.Layer);
		Assert.Single(button.Children);
	}

	[Fact]
	public void ReplacingButtonTextKeepsOneChild()
	{
		var button = new ColoredButton();
		button.Text = new Label { Text = "ok" };
		button.SetAnchored(Vector2.Zero, Vector2.Zero, new Vector2(80f, 30f));

		var root = new UiRoot();
		root.Add(button);
		root.Resize(new Vector2(400f, 300f));

		Assert.Same(button.Text, Assert.Single(button.Children));
		Assert.Equal(button.Bounds, button.Text.Bounds);
	}

	[Fact]
	public void SetSizeResizesAnchoredElementInPlace()
	{
		var element = new UiElement();
		element.SetAnchored(new Vector2(0.5f, 0.5f), Vector2.Zero, new Vector2(200f, 80f), new Vector2(0.5f, 0.5f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		element.Size = new Vector2(120f, 50f);

		Assert.Equal(new RectangleF(340f, 275f, 120f, 50f), element.Bounds);
	}

	[Fact]
	public void SetSizeKeepsCenterAlignment()
	{
		var element = new UiElement();
		element.SetAligned(HorizontalAlignment.Center, VerticalAlignment.Center, new Vector2(200f, 80f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(300f, 260f, 200f, 80f), element.Bounds);

		element.SetSize(new Vector2(100f, 40f));

		Assert.Equal(new RectangleF(350f, 280f, 100f, 40f), element.Bounds);
	}

	[Fact]
	public void SetSizeStopsStretchedElementFromStretching()
	{
		var element = new UiElement();
		element.SetStretch(new Vector2(10f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(10f, 10f, 780f, 580f), element.Bounds);

		element.SetSize(new Vector2(100f, 50f));

		Assert.Equal(new RectangleF(10f, 10f, 100f, 50f), element.Bounds);

		root.Resize(new Vector2(1024f, 768f));

		Assert.Equal(new RectangleF(10f, 10f, 100f, 50f), element.Bounds);
	}

	[Fact]
	public void NegativeSizeIsRejected()
	{
		var element = new UiElement();

		Assert.Throws<ArgumentOutOfRangeException>(() => element.SetSize(new Vector2(-1f, 10f)));
		Assert.Throws<ArgumentOutOfRangeException>(() => element.SetSize(new Vector2(10f, -1f)));
	}

	[Fact]
	public void AnchorAndOffsetChangesRefreshBoundsImmediately()
	{
		var element = new UiElement();

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(800f, 600f));

		Assert.Equal(new RectangleF(0f, 0f, 0f, 0f), element.Bounds);

		element.AnchorMax = Vector2.One;

		Assert.Equal(new RectangleF(0f, 0f, 800f, 600f), element.Bounds);

		element.OffsetMin = new Vector2(10f, 20f);

		Assert.Equal(new RectangleF(10f, 20f, 790f, 580f), element.Bounds);

		element.SetOffsets(Vector2.Zero, new Vector2(-10f, -20f));

		Assert.Equal(new RectangleF(0f, 0f, 790f, 580f), element.Bounds);
	}

	[Fact]
	public void AddingChildToLaidOutElementLaysItOutImmediately()
	{
		var root = new UiRoot();
		root.Resize(new Vector2(800f, 600f));

		var element = new UiElement();
		element.SetStretch(Vector2.Zero);
		root.Add(element);

		Assert.Equal(new RectangleF(0f, 0f, 800f, 600f), element.Bounds);
	}

	[Fact]
	public void SetStretchFillsParentAfterTheElementWasSized()
	{
		var element = new UiElement();
		element.SetSize(new Vector2(400f, 300f));

		var root = new UiRoot();
		root.Add(element);
		root.Resize(new Vector2(1280f, 720f));

		element.SetAnchors(Vector2.Zero, Vector2.One);
		element.SetStretch(Vector2.Zero);

		Assert.Equal(new RectangleF(0f, 0f, 1280f, 720f), element.Bounds);
	}

	private static ColoredButton FixedButton(Vector2 size)
	{
		var button = new ColoredButton();
		button.SetAnchored(Vector2.Zero, Vector2.Zero, size);

		return button;
	}

	private static PointerInput Pointer(Vector2 position, bool down, bool pressed, bool released)
		=> new(position, down, pressed, released);
}