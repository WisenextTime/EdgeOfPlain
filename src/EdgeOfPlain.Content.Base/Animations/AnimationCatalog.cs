using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Threading;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Core.Framework.Graphics;
using FixedMathSharp;
using Zio;

namespace EdgeOfPlain.Content.Base.Animations;

public sealed class CompiledAnimationClip
{
	private readonly int[] _frameIndices;

	internal CompiledAnimationClip(
		string name,
		int[] frameIndices,
		Rectangle[] rectangles,
		Fixed64 frameDuration,
		bool loop)
	{
		Name = name;
		_frameIndices = frameIndices;
		FrameIndices = Array.AsReadOnly(frameIndices);
		FrameDuration = frameDuration;
		Duration = frameDuration * (Fixed64)frameIndices.Length;
		Loop = loop;
		Sprite = new SpriteAnimation(rectangles, (float)frameDuration, loop);
	}

	public string Name { get; }

	public SpriteAnimation Sprite { get; }

	public IReadOnlyList<int> FrameIndices { get; }

	public Fixed64 FrameDuration { get; }

	public Fixed64 Duration { get; }

	public bool Loop { get; }

	public int GetSequenceIndex(Fixed64 time)
	{
		if (time <= Fixed64.Zero) return 0;

		var raw = (long)FixedMath.Floor(time / FrameDuration);
		if (raw <= 0) return 0;

		var count = _frameIndices.Length;
		if (!Loop)
			return raw >= count - 1 ? count - 1 : (int)raw;

		return (int)(raw % count);
	}

	public int GetSpriteFrameIndex(Fixed64 time) => _frameIndices[GetSequenceIndex(time)];

	public Rectangle GetFrameRectangle(Fixed64 time) => Sprite.Frames[GetSequenceIndex(time)];
}

public sealed class AnimationBlueprint
{
	private readonly Dictionary<string, CompiledAnimationClip> _clips;

	internal AnimationBlueprint(int id, string key, AnimationTrait definition, UPath? texturePath = null)
	{
		Id = id;
		Key = key;
		TexturePath = texturePath;
		FrameWidth = definition.FrameWidth;
		FrameHeight = definition.FrameHeight;

		if (FrameWidth <= 0)
			throw new InvalidOperationException($"Animation '{key}' must have a positive FrameWidth.");
		if (FrameHeight <= 0)
			throw new InvalidOperationException($"Animation '{key}' must have a positive FrameHeight.");

		_clips = new Dictionary<string, CompiledAnimationClip>(definition.Clips.Count, StringComparer.OrdinalIgnoreCase);

		var stepX = FrameWidth + definition.SpacingX;
		var stepY = FrameHeight + definition.SpacingY;

		foreach (var (name, clipDef) in definition.Clips)
		{
			if (string.IsNullOrWhiteSpace(name))
				throw new InvalidOperationException($"Animation '{key}' contains an empty clip name.");
			if (clipDef is null || clipDef.Frames.Count == 0)
				throw new InvalidOperationException($"Animation '{key}' clip '{name}' requires at least one frame.");
			if (clipDef.FrameDuration <= Fixed64.Zero)
				throw new InvalidOperationException($"Animation '{key}' clip '{name}' must have a positive FrameDuration.");

			var frameIndices = new int[clipDef.Frames.Count];
			var rects = new Rectangle[clipDef.Frames.Count];

			for (var i = 0; i < clipDef.Frames.Count; i++)
			{
				var frameIndex = clipDef.Frames[i];
				if (frameIndex < 0)
					throw new InvalidOperationException(
						$"Animation '{key}' clip '{name}' contains negative frame index {frameIndex}.");

				var col = definition.Columns > 0 ? frameIndex % definition.Columns : frameIndex;
				var row = definition.Columns > 0 ? frameIndex / definition.Columns : 0;

				frameIndices[i] = frameIndex;
				rects[i] = new Rectangle(col * stepX, row * stepY, FrameWidth, FrameHeight);
			}

			var compiled = new CompiledAnimationClip(name, frameIndices, rects, clipDef.FrameDuration, clipDef.Loop);
			_clips[name] = compiled;
		}

		_clips.TryGetValue("idle", out var idle);
		_clips.TryGetValue("move", out var move);
		_clips.TryGetValue("attack", out var attack);
		Idle = idle;
		Move = move;
		Attack = attack;
	}

	public int Id { get; }

	public string Key { get; }

	public UPath? TexturePath { get; }

	public int FrameWidth { get; }

	public int FrameHeight { get; }

	public CompiledAnimationClip? Idle { get; }

	public CompiledAnimationClip? Move { get; }

	public CompiledAnimationClip? Attack { get; }

	public IReadOnlyDictionary<string, CompiledAnimationClip> Clips => _clips;

	public bool TryGetClip(AnimationState state, [NotNullWhen(true)] out CompiledAnimationClip? clip)
	{
		clip = state switch
		{
			AnimationState.Move => Move ?? Idle,
			AnimationState.Attack => Attack ?? Idle,
			_ => Idle,
		};
		return clip is not null;
	}

	public bool TryResolveSprite(
		in AnimationComponent component,
		Fixed64 interpolationOffset,
		[NotNullWhen(true)] out SpriteAnimation? animation,
		out float animationTime)
	{
		if (!TryGetClip(component.State, out var clip))
		{
			animation = null;
			animationTime = 0f;
			return false;
		}

		var total = component.StateTime + interpolationOffset;
		animation = clip.Sprite;
		animationTime = total > Fixed64.Zero ? (float)total : 0f;
		return true;
	}
}

public sealed class AnimationCatalog
{
	public const int NoneId = 0;

	private readonly Lock _gate = new();
	private readonly List<AnimationBlueprint> _byId = [];
	private readonly Dictionary<string, int> _idByKey = new(StringComparer.Ordinal);

	public int Count
	{
		get
		{
			lock (_gate) return _byId.Count;
		}
	}

	public int Register(string key, AnimationTrait trait, UPath? texturePath = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(trait);

		lock (_gate)
		{
			if (_idByKey.TryGetValue(key, out var existingId)) return existingId;

			var id = _byId.Count + 1;
			var blueprint = new AnimationBlueprint(id, key, trait, texturePath);
			_byId.Add(blueprint);
			_idByKey.Add(key, id);
			return id;
		}
	}

	public AnimationBlueprint Get(int id)
	{
		if (TryGet(id, out var blueprint)) return blueprint;

		throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown animation blueprint id.");
	}

	public bool TryGet(int id, [NotNullWhen(true)] out AnimationBlueprint? blueprint)
	{
		lock (_gate)
		{
			var index = id - 1;
			if ((uint)index < (uint)_byId.Count)
			{
				blueprint = _byId[index];
				return true;
			}

			blueprint = null;
			return false;
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			_byId.Clear();
			_idByKey.Clear();
		}
	}
}
