using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Animations;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;
using Zio;

namespace EdgeOfPlain.Client.Rendering;

public sealed class UnitRenderer
{
	public const uint DefaultUnitLayer = 10;
	public const uint DefaultTurretLayer = DefaultUnitLayer + 1;
	public const float DefaultUnitVisualSize = 40f;

	public static readonly UPath FactionColorShaderPath = "/assets/base/Shaders/factionColor.glsl";

	private static readonly QueryDescription _unitQuery =
		new QueryDescription().WithAll<TransformComponent, HealthComponent>();
	private static readonly QueryDescription _turretQuery =
		new QueryDescription().WithAll<TransformComponent, TurretMountComponent>();
	private static readonly Vector2 _defaultUnitOrigin = new(DefaultUnitVisualSize / 2f, DefaultUnitVisualSize / 2f);

	private readonly Dictionary<UPath, Vector2> _originCache = [];
	private readonly RenderMetadata _metadata = new();

	public void Draw(
		SpriteBatch sprites,
		GameWorld world,
		Camera2D? camera,
		Fixed64 alpha,
		UPath? fallbackTexture = null,
		Fixed64? stepDuration = null,
		uint layer = DefaultUnitLayer)
	{
		ArgumentNullException.ThrowIfNull(sprites);
		ArgumentNullException.ThrowIfNull(world);

		sprites.Begin(camera);
		DrawUnits(sprites, world, alpha, fallbackTexture, stepDuration, layer);
		sprites.End();
	}

	public void DrawUnits(
		SpriteBatch sprites,
		GameWorld world,
		Fixed64 alpha,
		UPath? fallbackTexture = null,
		Fixed64? stepDuration = null,
		uint layer = DefaultUnitLayer,
		FogOfWarService? fog = null,
		int viewerPlayerId = -1)
	{
		ArgumentNullException.ThrowIfNull(sprites);
		ArgumentNullException.ThrowIfNull(world);

		world.Content.TryGetExtension<AnimationCatalog>(out var animations);
		var animOffset = alpha * (stepDuration ?? GameLoop.DefaultFixedStep);
		var activeFog = fog is { Enabled: true } && viewerPlayerId >= 0 ? fog : null;

		var forEach = new DrawUnitForEach(
			_metadata, sprites, world, animations, alpha, fallbackTexture, animOffset, layer, activeFog, viewerPlayerId);
		world.World.InlineEntityQuery<DrawUnitForEach, TransformComponent, HealthComponent>(
			in _unitQuery, ref forEach);

		if (world.Content.TryGetExtension<TurretVisualCatalog>(out var turretVisuals) &&
		    turretVisuals.Count > 0 &&
		    world.World.CountEntities(in _turretQuery) > 0)
		{
			var turretForEach = new DrawTurretForEach(
				this, sprites, world, turretVisuals, alpha, layer + 1, activeFog, viewerPlayerId);
			world.World.InlineQuery<DrawTurretForEach, TransformComponent, TurretMountComponent>(
				in _turretQuery, ref turretForEach);
		}
	}

	public void Reset() => _originCache.Clear();

	private Vector2 ResolveOrigin(SpriteBatch sprites, UPath texturePath)
	{
		if (_originCache.TryGetValue(texturePath, out var cached)) return cached;

		var data = sprites.ResolveTexture(texturePath);
		var origin = new Vector2(data.Source.Width / 2f, data.Source.Height / 2f);
		_originCache[texturePath] = origin;
		return origin;
	}

	private struct DrawTurretForEach(
		UnitRenderer renderer,
		SpriteBatch sprites,
		GameWorld world,
		TurretVisualCatalog turretVisuals,
		Fixed64 alpha,
		uint layer,
		FogOfWarService? fog,
		int viewerPlayerId)
		: IForEach<TransformComponent, TurretMountComponent>
	{
		public void Update(ref TransformComponent transform, ref TurretMountComponent mount)
		{
			if (mount.VisualId == TurretVisualCatalog.NoneId) return;
			if (!turretVisuals.TryGet(mount.VisualId, out var visual) ||
			    visual.TexturePath is not { IsEmpty: false } texturePath)
				return;

			if (!world.Units.TryResolve(world.World, mount.Parent, out var parent) || !parent.IsAlive())
				return;
			if (parent.TryGet<HealthComponent>(out var health) && health.Health <= 0)
				return;
			if (fog is not null && !fog.IsUnitVisibleTo(world, viewerPlayerId, parent))
				return;

			var ownerPlayerId = parent.TryGet<OwnerComponent>(out var owner)
				? owner.PlayerId
				: OwnerComponent.Unassigned;
			var factionColor = ColorF.GetFactionColor(ownerPlayerId);

			var position = Vector2d.Lerp(transform.PreviousPosition, transform.Position, alpha);
			var rotation = AngleExtension.LerpAngle(transform.PreviousRotation, transform.Rotation, alpha);
			var origin = renderer.ResolveOrigin(sprites, texturePath);

			var metadata = renderer._metadata;
			metadata.Texture = texturePath;
			metadata.Shader = FactionColorShaderPath;
			metadata.Layer = layer;
			metadata.Color = factionColor;
			metadata.Source = null;
			metadata.Animation = null;
			metadata.AnimationTime = 0f;
			metadata.NineSlice = null;
			metadata.Size = null;
			metadata.Scale = Vector2.One;
			metadata.Rotation = (float)rotation;
			metadata.Origin = origin;

			sprites.Draw(metadata, (float)position.X, (float)position.Y);
		}
	}

	private struct DrawUnitForEach(
		RenderMetadata metadata,
		SpriteBatch sprites,
		GameWorld world,
		AnimationCatalog? animations,
		Fixed64 alpha,
		UPath? fallbackTexture,
		Fixed64 animOffset,
		uint layer,
		FogOfWarService? fog,
		int viewerPlayerId)
		: IForEachWithEntity<TransformComponent, HealthComponent>
	{
		public void Update(Entity entity, ref TransformComponent transform, ref HealthComponent health)
		{
			if (health.Health <= 0) return;
			if (fog is not null && !fog.IsUnitVisibleTo(world, viewerPlayerId, entity)) return;

			var ownerPlayerId = entity.TryGet<OwnerComponent>(out var owner)
				? owner.PlayerId
				: OwnerComponent.Unassigned;
			var factionColor = ColorF.GetFactionColor(ownerPlayerId);

			var position = Vector2d.Lerp(transform.PreviousPosition, transform.Position, alpha);
			var rotation = AngleExtension.LerpAngle(transform.PreviousRotation, transform.Rotation, alpha);

			if (animations is not null &&
			    entity.TryGet<AnimationComponent>(out var anim) &&
			    animations.TryGet(anim.AnimationSetId, out var animBp) &&
			    animBp.TryResolveSprite(in anim, animOffset, out var spriteAnimation, out var animationTime))
			{
				var texture = animBp.TexturePath ?? fallbackTexture;
				if (texture is not { IsEmpty: false } resolvedTexture) return;

				metadata.Texture = resolvedTexture;
				metadata.Shader = FactionColorShaderPath;
				metadata.Layer = layer;
				metadata.Color = factionColor;
				metadata.Source = null;
				metadata.Animation = spriteAnimation;
				metadata.AnimationTime = animationTime;
				metadata.NineSlice = null;
				metadata.Size = new Vector2(animBp.FrameWidth, animBp.FrameHeight);
				metadata.Scale = Vector2.One;
				metadata.Rotation = (float)rotation;
				metadata.Origin = new Vector2(animBp.FrameWidth / 2f, animBp.FrameHeight / 2f);

				sprites.Draw(metadata, (float)position.X, (float)position.Y);
				return;
			}

			if (fallbackTexture is not { IsEmpty: false } fallback) return;

			metadata.Texture = fallback;
			metadata.Shader = FactionColorShaderPath;
			metadata.Layer = layer;
			metadata.Color = factionColor;
			metadata.Source = null;
			metadata.Animation = null;
			metadata.AnimationTime = 0f;
			metadata.NineSlice = null;
			metadata.Size = new Vector2(DefaultUnitVisualSize);
			metadata.Scale = Vector2.One;
			metadata.Rotation = (float)rotation;
			metadata.Origin = _defaultUnitOrigin;

			sprites.Draw(metadata, (float)position.X, (float)position.Y);
		}
	}
}
