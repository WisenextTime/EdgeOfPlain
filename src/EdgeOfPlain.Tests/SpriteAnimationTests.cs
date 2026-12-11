using System;
using System.Collections.Generic;
using System.Drawing;
using EdgeOfPlain.Core.Framework.Graphics;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class SpriteAnimationTests
{
	[Fact]
	public void FrameIndexFollowsFrameDuration()
	{
		var animation = Animation(4, 0.25f);

		Assert.Equal(0, animation.GetFrameIndex(0f));
		Assert.Equal(0, animation.GetFrameIndex(0.24f));
		Assert.Equal(1, animation.GetFrameIndex(0.25f));
		Assert.Equal(3, animation.GetFrameIndex(0.9f));
	}

	[Fact]
	public void LoopingAnimationWrapsAtTheEnd()
	{
		var animation = Animation(4, 0.25f);

		Assert.Equal(3, animation.GetFrameIndex(0.99f));
		Assert.Equal(0, animation.GetFrameIndex(1f));
		Assert.Equal(1, animation.GetFrameIndex(1.25f));
	}

	[Fact]
	public void NonLoopingAnimationClampsToTheLastFrame()
	{
		var animation = Animation(4, 0.25f, loop: false);

		Assert.Equal(3, animation.GetFrameIndex(0.75f));
		Assert.Equal(3, animation.GetFrameIndex(100f));
	}

	[Fact]
	public void NegativeAndNonFiniteTimesUseTheFirstFrame()
	{
		var animation = Animation(4, 0.25f);

		Assert.Equal(0, animation.GetFrameIndex(-1f));
		Assert.Equal(0, animation.GetFrameIndex(float.NaN));
		Assert.Equal(0, animation.GetFrameIndex(float.PositiveInfinity));
		Assert.Equal(0, animation.GetFrameIndex(float.NegativeInfinity));
	}

	[Fact]
	public void GetFrameReturnsTheSelectedRectangle()
	{
		var frames = new[] { new Rectangle(0, 0, 16, 16), new Rectangle(16, 0, 16, 16) };
		var animation = new SpriteAnimation(frames, 0.25f);

		Assert.Equal(frames[0], animation.GetFrame(0f));
		Assert.Equal(frames[1], animation.GetFrame(0.25f));
	}

	[Fact]
	public void ConstructorCopiesFrames()
	{
		var frames = new List<Rectangle> { new(0, 0, 8, 8) };
		var animation = new SpriteAnimation(frames, 1f);

		frames.Add(new Rectangle(8, 0, 8, 8));
		frames[0] = new Rectangle(99, 99, 8, 8);

		Assert.Single(animation.Frames);
		Assert.Equal(new Rectangle(0, 0, 8, 8), animation.Frames[0]);
	}

	[Fact]
	public void DurationIsFrameCountTimesFrameDuration()
	{
		var animation = Animation(4, 0.25f);

		Assert.Equal(4, animation.FrameCount);
		Assert.Equal(1f, animation.Duration);
	}

	[Fact]
	public void EmptyFrameListIsRejected()
	{
		Assert.Throws<ArgumentException>(() => new SpriteAnimation([], 0.1f));
	}

	[Theory]
	[InlineData(0f)]
	[InlineData(-0.1f)]
	[InlineData(float.NaN)]
	[InlineData(float.PositiveInfinity)]
	public void InvalidFrameDurationIsRejected(float frameDuration)
	{
		Assert.Throws<ArgumentOutOfRangeException>(
			() => new SpriteAnimation([new Rectangle(0, 0, 8, 8)], frameDuration));
	}

	[Fact]
	public void NonPositiveFrameSizeIsRejected()
	{
		Assert.Throws<ArgumentException>(
			() => new SpriteAnimation([new Rectangle(0, 0, 0, 8)], 0.1f));
	}

	[Fact]
	public void FromGridLaysOutFramesRowMajor()
	{
		var animation = SpriteAnimation.FromGrid(
			new Rectangle(2, 4, 16, 16),
			columns: 2,
			frameCount: 5,
			frameDuration: 0.1f,
			spacing: new Point(1, 2));

		Assert.Equal(
			new[]
			{
				new Rectangle(2, 4, 16, 16),
				new Rectangle(19, 4, 16, 16),
				new Rectangle(2, 22, 16, 16),
				new Rectangle(19, 22, 16, 16),
				new Rectangle(2, 40, 16, 16)
			},
			animation.Frames);
	}

	[Fact]
	public void FromGridValidatesColumnsAndFrameCount()
	{
		Assert.Throws<ArgumentOutOfRangeException>(
			() => SpriteAnimation.FromGrid(new Rectangle(0, 0, 8, 8), 0, 1, 0.1f));
		Assert.Throws<ArgumentOutOfRangeException>(
			() => SpriteAnimation.FromGrid(new Rectangle(0, 0, 8, 8), 1, 0, 0.1f));
	}

	private static SpriteAnimation Animation(int frameCount, float frameDuration, bool loop = true)
	{
		var frames = new Rectangle[frameCount];

		for (var index = 0; index < frames.Length; index++)
			frames[index] = new Rectangle(index * 16, 0, 16, 16);

		return new SpriteAnimation(frames, frameDuration, loop);
	}
}
