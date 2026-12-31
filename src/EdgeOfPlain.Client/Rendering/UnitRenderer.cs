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

		world.World.Query(in _unitQuery, (Entity entity, ref TransformComponent transform, ref HealthComponent health) =>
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

				_metadata.Texture = resolvedTexture;
				_metadata.Shader = FactionColorShaderPath;
				_metadata.Layer = layer;
				_metadata.Color = factionColor;
				_metadata.Source = null;
				_metadata.Animation = spriteAnimation;
				_metadata.AnimationTime = animationTime;
				_metadata.NineSlice = null;
				_metadata.Size = new Vector2(animBp.FrameWidth, animBp.FrameHeight);
				_metadata.Scale = Vector2.One;
				_metadata.Rotation = (float)rotation;
				_metadata.Origin = new Vector2(animBp.FrameWidth / 2f, animBp.FrameHeight / 2f);

				sprites.Draw(_metadata, (float)position.X, (float)position.Y);
				return;
			}

			if (fallbackTexture is not { IsEmpty: false } fallback) return;

			_metadata.Texture = fallback;
			_metadata.Shader = FactionColorShaderPath;
			_metadata.Layer = layer;
			_metadata.Color = factionColor;
			_metadata.Source = null;
			_metadata.Animation = null;
			_metadata.AnimationTime = 0f;
			_metadata.NineSlice = null;
			_metadata.Size = new Vector2(DefaultUnitVisualSize);
			_metadata.Scale = Vector2.One;
			_metadata.Rotation = (float)rotation;
			_metadata.Origin = _defaultUnitOrigin;

			sprites.Draw(_metadata, (float)position.X, (float)position.Y);
		});
	}

	public void Reset() { }
}
