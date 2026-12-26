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

		world.World.Query(in _flightQuery, (ref TransformComponent transform, ref ProjectileComponent projectile) =>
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
			var origin = ResolveOrigin(sprites, texturePath);

			sprites.Draw(
				new RenderMetadata
				{
					Texture = texturePath,
					Layer = layer,
					Origin = origin,
					Rotation = (float)rotation,
				},
				(float)position.X,
				(float)position.Y);
		});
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
}
