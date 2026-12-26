using System;
using System.Drawing;
using Arch.Core.Extensions;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using SFML.Graphics;
using SFML.System;
using Xunit;
using Zio;

namespace EdgeOfPlain.Client.Tests;

public sealed class ProjectileRendererTests : IDisposable
{
	private readonly ClientAssetCatalog _assets = new();
	private readonly UiFonts _fonts = new();

	public void Dispose()
	{
		_assets.Dispose();
		_fonts.Dispose();
	}

	[Fact]
	public void DrawRendersInterpolatedNaturalSizedBulletAndSkipsTexturelessAndBeams()
	{
		var content = GameContent.CreateDefault();
		content.Components.Register<ProjectileComponent>();
		content.Components.Register<PierceComponent>();
		content.Components.Register<AreaDamageComponent>();
		content.Components.Register<BeamEffectComponent>();
		content.Components.Register<ArcEffectComponent>();
		var catalog = content.GetOrAddExtension(static () => new ProjectileCatalog());

		var bulletId = catalog.Register("render:rifle", new ProjectileDef
		{
			DirectDamage = 8,
			Texture = "Textures/Bullets/bullets#rifle",
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)420, Lifetime = (Fixed64)0.5, HitRadius = (Fixed64)2 },
		});
		var silentId = catalog.Register("render:silent", new ProjectileDef
		{
			DirectDamage = 8,
			Texture = "",
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)200, Lifetime = (Fixed64)0.5 },
		});
		var beamId = catalog.Register("render:beam", new ProjectileDef
		{
			DirectDamage = 8,
			Texture = "Textures/Bullets/bullets#rifle",
			Delivery = new InstantDeliveryDef { BeamWidth = (Fixed64)2, BeamDuration = (Fixed64)0.5 },
		});

		var texturePath = catalog.Get(bulletId).TexturePath!.Value;
		var atlasPath = new UPath("/assets/base/Textures/Bullets/bullets.png");
		_assets.Add(atlasPath, new Texture(new Vector2u(12, 5)));
		_assets.Add(
			TextureData.NormalizeKey(texturePath),
			new TextureData(
				"rifle",
				atlasPath,
				new Rectangle(0, 0, 12, 5),
				new RectangleF(0f, 0f, 1f, 1f)));

		using var world = new GameWorld(GameMap.Build(new Map(4, 4), content), content);

		var bullet = catalog.Get(bulletId).CreateFlightEntity(
			world.World,
			new Vector2d((Fixed64)100, (Fixed64)100),
			Fixed64.Zero,
			ownerPlayerId: 0,
			sourceUnitId: UnitId.Invalid,
			ProjectileTarget.None,
			world.AllocateSimulationId());
		var tr = bullet.Get<TransformComponent>();
		tr.PreviousPosition = new Vector2d((Fixed64)100, (Fixed64)100);
		tr.Position = new Vector2d((Fixed64)140, (Fixed64)100);
		bullet.Set(tr);

		// Textureless flight projectile and instant beam must be skipped.
		catalog.Get(silentId).CreateFlightEntity(
			world.World, Vector2d.Zero, Fixed64.Zero, 0, UnitId.Invalid, ProjectileTarget.None, world.AllocateSimulationId());
		catalog.Get(beamId).CreateBeamEffect(
			world.World, Vector2d.Zero, new Vector2d((Fixed64)50, Fixed64.Zero), world.AllocateSimulationId());

		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target, _assets, _fonts);
		var renderer = new ProjectileRenderer();

		renderer.Draw(batch, world, camera: null, alpha: (Fixed64)0.5);

		Assert.Equal(1, batch.DrawnSprites);
		var vertices = Assert.Single(target.VertexBatches).Vertices;
		Assert.Equal(114f, vertices[0].Position.X, precision: 2);
		Assert.Equal(97.5f, vertices[0].Position.Y, precision: 2);
		Assert.Equal(126f, vertices[2].Position.X, precision: 2);
		Assert.Equal(102.5f, vertices[2].Position.Y, precision: 2);
	}

	[Fact]
	public void ImpactedBulletInterpolatesAtConstantSpeedUntilImpactAlphaThenHides()
	{
		var content = GameContent.CreateDefault();
		content.Components.Register<ProjectileComponent>();
		content.Components.Register<PierceComponent>();
		content.Components.Register<AreaDamageComponent>();
		content.Components.Register<BeamEffectComponent>();
		content.Components.Register<ArcEffectComponent>();
		var catalog = content.GetOrAddExtension(static () => new ProjectileCatalog());

		var bulletId = catalog.Register("render:impacted", new ProjectileDef
		{
			DirectDamage = 8,
			Texture = "Textures/Bullets/bullets#rifle",
			Delivery = new FlightDeliveryDef { Speed = (Fixed64)100, Lifetime = (Fixed64)1 },
		});

		var texturePath = catalog.Get(bulletId).TexturePath!.Value;
		var atlasPath = new UPath("/assets/base/Textures/Bullets/bullets.png");
		_assets.Add(atlasPath, new Texture(new Vector2u(12, 5)));
		_assets.Add(
			TextureData.NormalizeKey(texturePath),
			new TextureData(
				"rifle",
				atlasPath,
				new Rectangle(0, 0, 12, 5),
				new RectangleF(0f, 0f, 1f, 1f)));

		using var world = new GameWorld(GameMap.Build(new Map(4, 4), content), content);
		var bullet = catalog.Get(bulletId).CreateFlightEntity(
			world.World,
			new Vector2d((Fixed64)100, (Fixed64)100),
			Fixed64.Zero,
			ownerPlayerId: 0,
			sourceUnitId: UnitId.Invalid,
			ProjectileTarget.None,
			world.AllocateSimulationId());

		var tr = bullet.Get<TransformComponent>();
		tr.PreviousPosition = new Vector2d((Fixed64)100, (Fixed64)100);
		tr.Position = new Vector2d((Fixed64)150, (Fixed64)100); // Impact halfway through tick
		bullet.Set(tr);

		var p = bullet.Get<ProjectileComponent>();
		p.HasImpacted = true;
		p.ImpactAlpha = (Fixed64)0.5;
		bullet.Set(p);

		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target, _assets, _fonts);
		var renderer = new ProjectileRenderer();

		// At alpha = 0.25 (halfway to ImpactAlpha = 0.5) -> center at x = 125.
		renderer.Draw(batch, world, camera: null, alpha: (Fixed64)0.25);
		Assert.Equal(1, batch.DrawnSprites);
		var midVerts = Assert.Single(target.VertexBatches).Vertices;
		Assert.Equal(119f, midVerts[0].Position.X, precision: 2);
		Assert.Equal(131f, midVerts[2].Position.X, precision: 2);

		// At alpha = 0.5 (exact impact instant) -> center at x = 150.
		target.VertexBatches.Clear();
		renderer.Draw(batch, world, camera: null, alpha: (Fixed64)0.5);
		Assert.Equal(1, batch.DrawnSprites);
		var hitVerts = Assert.Single(target.VertexBatches).Vertices;
		Assert.Equal(144f, hitVerts[0].Position.X, precision: 2);
		Assert.Equal(156f, hitVerts[2].Position.X, precision: 2);

		// Past ImpactAlpha (0.6 > 0.5) -> hidden.
		target.VertexBatches.Clear();
		renderer.Draw(batch, world, camera: null, alpha: (Fixed64)0.6);
		Assert.Equal(0, batch.DrawnSprites);
	}
}
