using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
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

	private static readonly QueryDescription _flightQuery =
		new QueryDescription().WithAll<TransformComponent, ProjectileComponent>();

	private readonly Dictionary<UPath, Vector2> _originCache = [];
	private readonly RenderMetadata _metadata = new();

	public void Draw(
		SpriteBatch sprites,
		GameWorld world,
		Camera2D? camera,
		Fixed64 alpha,
		uint layer = DefaultProjectileLayer)
	{
		ArgumentNullException.ThrowIfNull(sprites);
		ArgumentNullException.ThrowIfNull(world);

		sprites.Begin(camera);
		DrawProjectiles(sprites, world, alpha, layer);
		sprites.End();
	}

	public void DrawProjectiles(
		SpriteBatch sprites,
		GameWorld world,
		Fixed64 alpha,
		uint layer = DefaultProjectileLayer)
	{
		ArgumentNullException.ThrowIfNull(sprites);
		ArgumentNullException.ThrowIfNull(world);

		if (!world.Content.TryGetExtension<ProjectileCatalog>(out var catalog)) return;

		var forEach = new DrawProjectileForEach(this, sprites, catalog, alpha, layer);
		world.World.InlineQuery<DrawProjectileForEach, TransformComponent, ProjectileComponent>(
			in _flightQuery, ref forEach);
	}

	public void Reset() => _originCache.Clear();

	private struct DrawProjectileForEach(
		ProjectileRenderer renderer,
		SpriteBatch sprites,
		ProjectileCatalog catalog,
		Fixed64 alpha,
		uint layer)
		: IForEach<TransformComponent, ProjectileComponent>
	{
		public void Update(ref TransformComponent transform, ref ProjectileComponent projectile)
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
			var rotation = AngleExtension.LerpAngle(transform.PreviousRotation, transform.Rotation, effectiveAlpha);
			var origin = renderer.ResolveOrigin(sprites, texturePath);

			var metadata = renderer._metadata;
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
