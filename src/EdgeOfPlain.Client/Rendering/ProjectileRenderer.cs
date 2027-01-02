using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Client.Rendering.Particles;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;
using Zio;

namespace EdgeOfPlain.Client.Rendering;

public sealed class ProjectileRenderer
{
	public const uint DefaultProjectileLayer = 20;
	private const float MaxEmitDelta = 0.1f;
	private const int MaxTrailEmissionsPerFrame = 6;

	private static readonly QueryDescription _flightQuery =
		new QueryDescription().WithAll<TransformComponent, ProjectileComponent>();

	private readonly Dictionary<UPath, Vector2> _originCache = [];
	private readonly Dictionary<long, TrailEmitterState> _trailStates = [];
	private readonly List<long> _staleTrailIds = [];
	private readonly RenderMetadata _metadata = new();
	private ulong _frameStamp;

	public void Draw(
		SpriteBatch sprites,
		GameWorld world,
		Camera2D? camera,
		Fixed64 alpha,
		uint layer = DefaultProjectileLayer,
		FogOfWarService? fog = null,
		int viewerPlayerId = -1,
		ParticleSystem? particles = null,
		float frameDelta = 0f)
	{
		ArgumentNullException.ThrowIfNull(sprites);
		ArgumentNullException.ThrowIfNull(world);

		sprites.Begin(camera);
		DrawProjectiles(sprites, world, alpha, layer, fog, viewerPlayerId, particles, frameDelta);
		sprites.End();
	}

	public void DrawProjectiles(
		SpriteBatch sprites,
		GameWorld world,
		Fixed64 alpha,
		uint layer = DefaultProjectileLayer,
		FogOfWarService? fog = null,
		int viewerPlayerId = -1,
		ParticleSystem? particles = null,
		float frameDelta = 0f)
	{
		ArgumentNullException.ThrowIfNull(sprites);
		ArgumentNullException.ThrowIfNull(world);

		if (!world.Content.TryGetExtension<ProjectileCatalog>(out var catalog)) return;

		var activeFog = fog is { Enabled: true } && viewerPlayerId >= 0 ? fog : null;
		var clampedDt = particles is not null && frameDelta > 0f && float.IsFinite(frameDelta)
			? MathF.Min(frameDelta, MaxEmitDelta)
			: 0f;
		var frameStamp = ++_frameStamp;

		var forEach = new DrawProjectileForEach(
			this, sprites, world, catalog, alpha, layer, activeFog, viewerPlayerId, particles, clampedDt, frameStamp);
		world.World.InlineEntityQuery<DrawProjectileForEach, TransformComponent, ProjectileComponent>(
			in _flightQuery, ref forEach);

		if (_trailStates.Count > 0)
			PruneStaleTrails(frameStamp);
	}

	public void Reset()
	{
		_originCache.Clear();
		_trailStates.Clear();
		_staleTrailIds.Clear();
		_frameStamp = 0;
	}

	private void EmitTrail(
		Entity entity,
		ProjectileTrailBlueprint trail,
		Vector2d position,
		float rotation,
		float scaleMul,
		uint layer,
		bool isAlly,
		ParticleSystem particles,
		float dt,
		ulong frameStamp)
	{
		var def = trail.Definition;
		if (def.EmitInterval <= 0f || def.Lifetime <= 0f) return;

		var simId = entity.TryGet<SimulationIdComponent>(out var idComp)
			? idComp.Id
			: (uint)entity.Id | (long)entity.Version << 32;

		var ox = (float)def.Offset.X * scaleMul;
		var oy = (float)def.Offset.Y * scaleMul;
		var cos = MathF.Cos(rotation);
		var sin = MathF.Sin(rotation);
		var nozzle = new Vector2(
			(float)position.X + ox * cos - oy * sin,
			(float)position.Y + ox * sin + oy * cos);

		var exhaustDir = rotation + MathF.PI;
		var burst = new ParticleBurstOptions
		{
			Texture = trail.TexturePath,
			Animation = trail.Animation,
			BaseSize = def is { FrameWidth: > 0, FrameHeight: > 0 }
				? new Vector2(def.FrameWidth, def.FrameHeight)
				: Vector2.Zero,
			Layer = layer > 0 ? layer - 1 : layer,
			Lifetime = def.Lifetime,
			LifetimeVariance = def.LifetimeVariance,
			StartScale = def.StartScale * scaleMul,
			EndScale = def.EndScale * scaleMul,
			StartColor = def.StartColor,
			EndColor = def.EndColor,
			SpeedMin = MathF.Max(0f, def.InitialSpeed - def.SpreadSpeed),
			SpeedMax = def.InitialSpeed + def.SpreadSpeed,
			SpreadAngle = 0.65f,
			Drag = def.Drag,
			PositionJitter = def.PositionJitter,
			AngularVelocityRange = def.AngularVelocity,
			RandomInitialRotation = def.RandomInitialRotation,
			SyncAnimationToLifetime = trail.Animation is not null,
			IgnoreFogOfWar = isAlly,
		};

		if (!_trailStates.TryGetValue(simId, out var state))
		{
			state = new TrailEmitterState
			{
				Accumulator = 0f,
				LastPosition = nozzle,
				LastSeenFrame = frameStamp,
			};
			particles.EmitBurst(in burst, nozzle, exhaustDir, count: 1);
			_trailStates[simId] = state;
			return;
		}

		state.Accumulator += dt;
		var emitCount = 0;
		var steps = (int)MathF.Floor(state.Accumulator / def.EmitInterval);
		if (steps > MaxTrailEmissionsPerFrame)
		{
			steps = MaxTrailEmissionsPerFrame;
			state.Accumulator = 0f;
		}
		else if (steps > 0)
		{
			state.Accumulator -= steps * def.EmitInterval;
		}

		for (var i = 1; i <= steps; i++)
		{
			var t = i / (float)steps;
			var emitPos = Vector2.Lerp(state.LastPosition, nozzle, t);
			particles.EmitBurst(in burst, emitPos, exhaustDir, count: 1);
			emitCount++;
		}

		if (emitCount > 0)
			state.LastPosition = nozzle;

		state.LastSeenFrame = frameStamp;
		_trailStates[simId] = state;
	}

	private void PruneStaleTrails(ulong frameStamp)
	{
		_staleTrailIds.Clear();
		foreach (var (id, state) in _trailStates)
		{
			if (state.LastSeenFrame != frameStamp)
				_staleTrailIds.Add(id);
		}

		for (var i = 0; i < _staleTrailIds.Count; i++)
			_trailStates.Remove(_staleTrailIds[i]);
	}

	private struct TrailEmitterState
	{
		public float Accumulator;
		public Vector2 LastPosition;
		public ulong LastSeenFrame;
	}

	private readonly struct DrawProjectileForEach(
		ProjectileRenderer renderer,
		SpriteBatch sprites,
		GameWorld world,
		ProjectileCatalog catalog,
		Fixed64 alpha,
		uint layer,
		FogOfWarService? fog,
		int viewerPlayerId,
		ParticleSystem? particles,
		float clampedDt,
		ulong frameStamp)
		: IForEachWithEntity<TransformComponent, ProjectileComponent>
	{
		public void Update(Entity entity, ref TransformComponent transform, ref ProjectileComponent projectile)
		{
			if (!catalog.TryGet(projectile.ProjectileId, out var blueprint)) return;
			if (blueprint.TexturePath is not { IsEmpty: false } texturePath) return;

			var effectiveAlpha = alpha;
			if (projectile.HasImpacted)
			{
				if (projectile.ImpactAlpha <= Fixed64.Zero || alpha > projectile.ImpactAlpha) return;
				effectiveAlpha = FixedMath.Clamp(alpha / projectile.ImpactAlpha, Fixed64.Zero, Fixed64.One);
			}

			var position = Vector2d.Lerp(transform.PreviousPosition, transform.Position, effectiveAlpha);
			var isAlly = entity.TryGet<OwnerComponent>(out var owner) &&
			             world.Players.AreAllies(viewerPlayerId, owner.PlayerId);
			if (fog is not null && !isAlly && !fog.IsPositionVisible(world.Players, viewerPlayerId, position))
				return;

			var rotation = AngleExtension.LerpAngle(transform.PreviousRotation, transform.Rotation, effectiveAlpha);
			var origin = renderer.ResolveOrigin(sprites, texturePath);
			var metadata = renderer._metadata;

			if (entity.TryGet<VerticalMissileComponent>(out var missile))
			{
				var alt = (float)FixedMath.Clamp(
					missile.PreviousAltitude + (missile.Altitude - missile.PreviousAltitude) * effectiveAlpha,
					Fixed64.Zero,
					Fixed64.One);
				var shadowLayer = layer >= 2 ? layer - 2 : (layer > 0 ? layer - 1 : layer);
				var shadowScale = 0.55f + 0.25f * (1f - alt);
				var shadowAlpha = (byte)Math.Clamp((int)MathF.Round(115f - 55f * alt), 35, 120);

				metadata.Texture = texturePath;
				metadata.Shader = null;
				metadata.Layer = shadowLayer;
				metadata.Color = new ColorF(0, 0, 0, shadowAlpha);
				metadata.Source = null;
				metadata.Animation = null;
				metadata.AnimationTime = 0f;
				metadata.NineSlice = null;
				metadata.Size = null;
				metadata.Scale = new Vector2(shadowScale);
				metadata.Rotation = (float)rotation;
				metadata.Origin = origin * shadowScale;

				sprites.Draw(metadata, (float)position.X + alt * 12f, (float)position.Y + alt * 14f);

				var missileScale = 0.65f + 0.70f * alt;
				metadata.Layer = layer;
				metadata.Color = ColorF.White;
				metadata.Scale = new Vector2(missileScale);
				metadata.Origin = origin * missileScale;

				sprites.Draw(metadata, (float)position.X, (float)position.Y);

				if (particles is not null && clampedDt > 0f && !projectile.HasImpacted && blueprint.Trail is { } missileTrail)
				{
					renderer.EmitTrail(
						entity, missileTrail, position, (float)rotation, missileScale, layer, isAlly, particles, clampedDt, frameStamp);
				}

				return;
			}

			metadata.Texture = texturePath;
			metadata.Shader = null;
			metadata.Layer = layer;
			metadata.Color = ColorF.White;
			metadata.Source = null;
			metadata.Animation = null;
			metadata.AnimationTime = 0f;
			metadata.NineSlice = null;
			metadata.Size = null;
			metadata.Scale = Vector2.One;
			metadata.Rotation = (float)rotation;
			metadata.Origin = origin;

			sprites.Draw(metadata, (float)position.X, (float)position.Y);

			if (particles is not null && clampedDt > 0f && !projectile.HasImpacted && blueprint.Trail is { } trail)
			{
				renderer.EmitTrail(
					entity, trail, position, (float)rotation, 1f, layer, isAlly, particles, clampedDt, frameStamp);
			}
		}
	}

	private Vector2 ResolveOrigin(SpriteBatch sprites, UPath texturePath)
	{
		if (_originCache.TryGetValue(texturePath, out var cached)) return cached;

		var data = sprites.ResolveTexture(texturePath);
		var origin = new Vector2(data.Source.Width / 2f, data.Source.Height / 2f);
		_originCache[texturePath] = origin;
		return origin;
	}
}
