using System;
using System.Collections.Generic;
using System.Drawing;

namespace EdgeOfPlain.Core.Framework.Graphics;

public sealed class SpriteAnimation
{
	public SpriteAnimation(IReadOnlyList<Rectangle> frames, float frameDuration, bool loop = true)
	{
		ArgumentNullException.ThrowIfNull(frames);

		if (frames.Count == 0)
			throw new ArgumentException("An animation requires at least one frame.", nameof(frames));

		if (!float.IsFinite(frameDuration) || frameDuration <= 0f)
			throw new ArgumentOutOfRangeException(
				nameof(frameDuration),
				frameDuration,
				"The frame duration must be finite and greater than zero.");

		var copy = new Rectangle[frames.Count];

		for (var index = 0; index < copy.Length; index++)
		{
			var frame = frames[index];

			if (frame.Width <= 0 || frame.Height <= 0)
				throw new ArgumentException($"Frame {index} must have a positive size.", nameof(frames));

			copy[index] = frame;
		}

		Frames = Array.AsReadOnly(copy);
		FrameDuration = frameDuration;
		Loop = loop;
	}

	public IReadOnlyList<Rectangle> Frames { get; }

	public float FrameDuration { get; }

	public bool Loop { get; }

	public int FrameCount => Frames.Count;

	public float Duration => FrameCount * FrameDuration;

	public static SpriteAnimation FromGrid(
		Rectangle firstFrame,
		int columns,
		int frameCount,
		float frameDuration,
		bool loop = true,
		Point spacing = default)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);

		if (firstFrame.Width <= 0 || firstFrame.Height <= 0)
			throw new ArgumentException("The frame size must be positive.", nameof(firstFrame));

		if (spacing.X < 0 || spacing.Y < 0)
			throw new ArgumentOutOfRangeException(nameof(spacing), spacing, "Frame spacing cannot be negative.");

		var frames = new Rectangle[frameCount];
		var stepX = firstFrame.Width + spacing.X;
		var stepY = firstFrame.Height + spacing.Y;

		for (var index = 0; index < frameCount; index++)
			frames[index] = new Rectangle(
				firstFrame.X + index % columns * stepX,
				firstFrame.Y + index / columns * stepY,
				firstFrame.Width,
				firstFrame.Height);

		return new SpriteAnimation(frames, frameDuration, loop);
	}

	public int GetFrameIndex(float time)
	{
		if (!float.IsFinite(time) || time <= 0f) return 0;

		var raw = Math.Floor((double)time / FrameDuration);

		if (!Loop) return raw >= FrameCount - 1 ? FrameCount - 1 : (int)raw;

		return (int)(raw % FrameCount);
	}

	public Rectangle GetFrame(float time) => Frames[GetFrameIndex(time)];
}
