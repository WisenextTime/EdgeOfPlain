using System;
using System.Numerics;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Animations;
using EdgeOfPlain.Content.Base.Animations.Components;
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
	public const float DefaultUnitVisualSize = 40f;

	public static readonly UPath FactionColorShaderPath = "/assets/base/Shaders/factionColor.glsl";

	private static readonly QueryDescription _unitQuery =
		new QueryDescription().WithAll<TransformComponent, HealthComponent>();
	private static readonly Vector2 _defaultUnitOrigin = new(DefaultUnitVisualSize / 2f, DefaultUnitVisualSize / 2f);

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
		uint layer = DefaultUnitLayer)
	{
		ArgumentNullException.ThrowIfNull(sprites);
		ArgumentNullException.ThrowIfNull(world);

		world.Content.TryGetExtension<AnimationCatalog>(out var animations);
		var animOffset = alpha * (stepDuration ?? GameLoop.DefaultFixedStep);

		var forEach = new DrawUnitForEach(_metadata, sprites, animations, alpha, fallbackTexture, animOffset, layer);
		world.World.InlineEntityQuery<DrawUnitForEach, TransformComponent, HealthComponent>(
			in _unitQuery, ref forEach);
	}

	public void Reset() { }

	private struct DrawUnitForEach(
		RenderMetadata metadata,
		SpriteBatch sprites,
		AnimationCatalog? animations,
		Fixed64 alpha,
		UPath? fallbackTexture,
		Fixed64 animOffset,
		uint layer)
		: IForEachWithEntity<TransformComponent, HealthComponent>
	{
		public void Update(Entity entity, ref TransformComponent transform, ref HealthComponent health)
		{
			if (health.Health <= 0) return;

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
