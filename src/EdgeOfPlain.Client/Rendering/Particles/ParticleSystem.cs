using System;
using System.Collections.Generic;
using System.Numerics;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using Zio;

namespace EdgeOfPlain.Client.Rendering.Particles;

public sealed class ParticleSystem
{
	public const uint DefaultParticleLayer = 19;
	public const int DefaultMaxParticles = 4096;
	private const float MaxFrameDelta = 0.1f;

	private readonly Particle[] _particles;
	private readonly Random _random;
	private readonly RenderMetadata _metadata = new();
	private readonly Dictionary<UPath, Vector2> _originCache = new(UPathComparer.Ordinal);

	private int _count;
	private int _evictCursor;

	public ParticleSystem(int maxParticles = DefaultMaxParticles, int? seed = null)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxParticles);

		_particles = new Particle[maxParticles];
		_random = seed is { } s ? new Random(s) : new Random();
	}

	public int ActiveCount => _count;

	public int Capacity => _particles.Length;

	public void Emit(in ParticleSpawn spawn)
	{
		if (spawn.Lifetime <= 0f || !float.IsFinite(spawn.Lifetime)) return;

		int index;
		if (_count < _particles.Length)
		{
			index = _count++;
		}
		else
		{
			index = _evictCursor++;
			if (_evictCursor >= _particles.Length) _evictCursor = 0;
		}

		_particles[index] = new Particle
		{
			Position = spawn.Position,
			Velocity = spawn.Velocity,
			Acceleration = spawn.Acceleration,
			Drag = MathF.Max(0f, spawn.Drag),
			Age = 0f,
			Lifetime = spawn.Lifetime,
			Rotation = spawn.Rotation,
			AngularVelocity = spawn.AngularVelocity,
			StartScale = spawn.StartScale,
			EndScale = spawn.EndScale,
			StartColor = spawn.StartColor,
			EndColor = spawn.EndColor,
			Texture = spawn.Texture,
			Animation = spawn.Animation,
			BaseSize = spawn.BaseSize,
			Layer = spawn.Layer,
			SyncAnimationToLifetime = spawn.SyncAnimationToLifetime,
			IgnoreFogOfWar = spawn.IgnoreFogOfWar,
		};
	}

	public void EmitBurst(in ParticleBurstOptions options, Vector2 position, float directionRad = 0f, int count = 1)
	{
		if (count <= 0 || options.Lifetime <= 0f) return;

		var minSpeed = MathF.Min(options.SpeedMin, options.SpeedMax);
		var maxSpeed = MathF.Max(options.SpeedMin, options.SpeedMax);
		var halfSpread = MathF.Max(0f, options.SpreadAngle) * 0.5f;
		var lifetimeVar = MathF.Max(0f, options.LifetimeVariance);
		var scaleVar = MathF.Max(0f, options.ScaleVariance);
		var jitter = MathF.Max(0f, options.PositionJitter);
		var angRange = MathF.Max(0f, options.AngularVelocityRange);

		for (var i = 0; i < count; i++)
		{
			var angle = directionRad + (halfSpread > 0f ? NextSignedFloat() * halfSpread : 0f);
			var speed = minSpeed + (maxSpeed > minSpeed ? _random.NextSingle() * (maxSpeed - minSpeed) : 0f);
			var pos = position;
			if (jitter > 0f)
			{
				pos.X += NextSignedFloat() * jitter;
				pos.Y += NextSignedFloat() * jitter;
			}

			var lifetime = options.Lifetime + (lifetimeVar > 0f ? NextSignedFloat() * lifetimeVar : 0f);
			if (lifetime <= 0.01f) lifetime = 0.01f;

			var scaleMul = scaleVar > 0f ? MathF.Max(0.1f, 1f + NextSignedFloat() * scaleVar) : 1f;
			var spawn = new ParticleSpawn
			{
				Position = pos,
				Velocity = new Vector2(MathF.Cos(angle) * speed, MathF.Sin(angle) * speed),
				Acceleration = options.Acceleration,
				Drag = options.Drag,
				Lifetime = lifetime,
				Rotation = options.RandomInitialRotation ? _random.NextSingle() * MathF.Tau : directionRad,
				AngularVelocity = angRange > 0f ? NextSignedFloat() * angRange : 0f,
				StartScale = options.StartScale * scaleMul,
				EndScale = options.EndScale * scaleMul,
				StartColor = options.StartColor,
				EndColor = options.EndColor,
				Texture = options.Texture,
				Animation = options.Animation,
				BaseSize = options.BaseSize,
				Layer = options.Layer,
				SyncAnimationToLifetime = options.SyncAnimationToLifetime,
				IgnoreFogOfWar = options.IgnoreFogOfWar,
			};
			Emit(in spawn);
		}
	}

	public void Update(float deltaSeconds)
	{
		if (deltaSeconds <= 0f || !float.IsFinite(deltaSeconds) || _count == 0) return;

		var dt = MathF.Min(deltaSeconds, MaxFrameDelta);
		var i = 0;
		while (i < _count)
		{
			ref var p = ref _particles[i];
			p.Age += dt;
			if (p.Age >= p.Lifetime)
			{
				var last = --_count;
				if (i < last) p = _particles[last];
				continue;
			}

			p.Velocity += p.Acceleration * dt;
			if (p.Drag > 0f)
			{
				var damping = MathF.Max(0f, 1f - p.Drag * dt);
				p.Velocity *= damping;
			}

			p.Position += p.Velocity * dt;
			p.Rotation += p.AngularVelocity * dt;
			i++;
		}
	}

	public void Draw(
		SpriteBatch sprites,
		GameWorld? world = null,
		FogOfWarService? fog = null,
		int viewerPlayerId = -1)
	{
		ArgumentNullException.ThrowIfNull(sprites);
		if (_count == 0) return;

		var activeFog = world is not null && fog is { Enabled: true } && viewerPlayerId >= 0 ? fog : null;
		var metadata = _metadata;

		for (var i = 0; i < _count; i++)
		{
			ref readonly var p = ref _particles[i];
			if (activeFog is not null && !p.IgnoreFogOfWar)
			{
				var worldPos = new Vector2d((Fixed64)p.Position.X, (Fixed64)p.Position.Y);
				if (!activeFog.IsPositionVisible(world!.Players, viewerPlayerId, worldPos))
					continue;
			}

			var t = Math.Clamp(p.Age / p.Lifetime, 0f, 1f);
			var color = p.StartColor.Lerp(p.EndColor, t);
			if (color.A == 0) continue;

			var scale = p.StartScale + (p.EndScale - p.StartScale) * t;
			if (scale <= 0f) continue;

			var animationTime = p.Age;
			if (p.SyncAnimationToLifetime && p.Animation is { } anim && anim.Duration > 0f)
				animationTime = Math.Clamp(t * anim.Duration, 0f, MathF.Max(0f, anim.Duration - 0.0001f));

			Vector2 baseOrigin;
			if (p.Animation is { } animated)
			{
				var frame = animated.Frames[0];
				baseOrigin = new Vector2(frame.Width * 0.5f, frame.Height * 0.5f);
			}
			else if (p.BaseSize.X > 0f && p.BaseSize.Y > 0f)
			{
				baseOrigin = p.BaseSize * 0.5f;
			}
			else if (p.Texture is { IsEmpty: false } texPath)
			{
				baseOrigin = ResolveOrigin(sprites, texPath);
			}
			else
			{
				baseOrigin = Vector2.Zero;
			}

			metadata.Texture = p.Texture;
			metadata.Shader = null;
			metadata.Layer = p.Layer;
			metadata.Color = color;
			metadata.Source = null;
			metadata.Animation = p.Animation;
			metadata.AnimationTime = animationTime;
			metadata.NineSlice = null;
			metadata.Size = p.BaseSize.X > 0f && p.BaseSize.Y > 0f ? p.BaseSize : null;
			metadata.Scale = new Vector2(scale);
			metadata.Rotation = p.Rotation;
			metadata.Origin = baseOrigin * scale;

			sprites.Draw(metadata, p.Position.X, p.Position.Y);
		}
	}

	public void Clear()
	{
		_count = 0;
		_evictCursor = 0;
	}

	public void Reset()
	{
		Clear();
		_originCache.Clear();
	}

	private Vector2 ResolveOrigin(SpriteBatch sprites, UPath texturePath)
	{
		if (_originCache.TryGetValue(texturePath, out var cached)) return cached;

		var data = sprites.ResolveTexture(texturePath);
		var origin = new Vector2(data.Source.Width * 0.5f, data.Source.Height * 0.5f);
		_originCache[texturePath] = origin;
		return origin;
	}

	private float NextSignedFloat() => _random.NextSingle() * 2f - 1f;
}
