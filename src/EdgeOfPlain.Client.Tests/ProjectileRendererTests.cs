using System;
using System.Drawing;
using Arch.Core.Extensions;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Rendering.Particles;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Content.Base.Vision;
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

	[Fact]
	public void VerticalMissileRendersOffsetShadowOnLowerLayerAndAltitudeScaledSpriteOnProjectileLayer()
	{
		var content = GameContent.CreateDefault();
		content.Components.Register<ProjectileComponent>();
		content.Components.Register<VerticalMissileComponent>();
		content.Components.Register<PierceComponent>();
		content.Components.Register<AreaDamageComponent>();
		content.Components.Register<BeamEffectComponent>();
		content.Components.Register<ArcEffectComponent>();
		var catalog = content.GetOrAddExtension(static () => new ProjectileCatalog());

		var missileId = catalog.Register("render:missile", new ProjectileDef
		{
			DirectDamage = 40,
			Texture = "Textures/Bullets/bullets#missile",
			Delivery = new VerticalMissileDeliveryDef
			{
				Speed = (Fixed64)260,
				LaunchSpeed = (Fixed64)16,
				TurnSpeed = (Fixed64)6.5,
				AscentDuration = (Fixed64)0.35,
				DiveDistance = (Fixed64)72,
				Lifetime = (Fixed64)3.5,
				HitRadius = (Fixed64)6,
			},
		});

		var texturePath = catalog.Get(missileId).TexturePath!.Value;
		var atlasPath = new UPath("/assets/base/Textures/Bullets/bullets.png");
		_assets.Add(atlasPath, new Texture(new Vector2u(18, 7)));
		_assets.Add(
			TextureData.NormalizeKey(texturePath),
			new TextureData(
				"missile",
				atlasPath,
				new Rectangle(0, 0, 18, 7),
				new RectangleF(0f, 0f, 1f, 1f)));

		using var world = new GameWorld(GameMap.Build(new Map(4, 4), content), content);
		var missile = catalog.Get(missileId).CreateVerticalMissileEntity(
			world.World,
			new Vector2d((Fixed64)100, (Fixed64)100),
			Fixed64.Zero,
			ownerPlayerId: 0,
			sourceUnitId: UnitId.Invalid,
			ProjectileTarget.None,
			world.AllocateSimulationId());

		var tr = missile.Get<TransformComponent>();
		tr.PreviousPosition = new Vector2d((Fixed64)100, (Fixed64)100);
		tr.Position = new Vector2d((Fixed64)120, (Fixed64)100);
		missile.Set(tr);

		var vm = missile.Get<VerticalMissileComponent>();
		vm.PreviousAltitude = (Fixed64)0.5;
		vm.Altitude = Fixed64.One;
		missile.Set(vm);

		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target, _assets, _fonts);
		var renderer = new ProjectileRenderer();

		// At alpha = 0.5: pos=(110, 100), alt=0.75.
		renderer.Draw(batch, world, camera: null, alpha: (Fixed64)0.5);

		Assert.Equal(2, batch.DrawnSprites);
		Assert.Equal(2, target.VertexBatches.Count);

		// First batch is shadow on layer - 1 (offset +9, +10.5)
		var shadowVerts = target.VertexBatches[0].Vertices;
		Assert.Equal(0, shadowVerts[0].Color.R);
		Assert.Equal(0, shadowVerts[0].Color.G);
		Assert.Equal(0, shadowVerts[0].Color.B);
		Assert.Equal((byte)74, shadowVerts[0].Color.A);
		var shadowCenterX = (shadowVerts[0].Position.X + shadowVerts[2].Position.X) * 0.5f;
		var shadowCenterY = (shadowVerts[0].Position.Y + shadowVerts[2].Position.Y) * 0.5f;
		Assert.Equal(119f, shadowCenterX, precision: 2);
		Assert.Equal(110.5f, shadowCenterY, precision: 2);

		// Second batch is missile sprite scaled to 0.65 + 0.70*0.75 = 1.175 -> width 18*1.175 = 21.15
		var missileVerts = target.VertexBatches[1].Vertices;
		Assert.Equal((byte)255, missileVerts[0].Color.R);
		Assert.Equal((byte)255, missileVerts[0].Color.A);
		var missileWidth = missileVerts[2].Position.X - missileVerts[0].Position.X;
		Assert.Equal(18f * 1.175f, missileWidth, precision: 2);
	}

	[Fact]
	public void VerticalMissileWithTrailEmitsSmokeOnMiddleLayerAndRespectsFogOfWar()
	{
		var content = GameContent.CreateDefault();
		content.Components.Register<ProjectileComponent>();
		content.Components.Register<VerticalMissileComponent>();
		content.Components.Register<PierceComponent>();
		content.Components.Register<AreaDamageComponent>();
		content.Components.Register<BeamEffectComponent>();
		content.Components.Register<ArcEffectComponent>();
		var catalog = content.GetOrAddExtension(static () => new ProjectileCatalog());

		var missileId = catalog.Register("render:missileTrail", new ProjectileDef
		{
			DirectDamage = 40,
			Texture = "Textures/Bullets/bullets#missile",
			Trail = new ParticleTrailDef
			{
				Texture = "Textures/Effects/effects#smokePuff",
				FrameWidth = 12,
				FrameHeight = 12,
				Columns = 4,
				FrameCount = 4,
				Offset = new Vector2d((Fixed64)(-8), Fixed64.Zero),
				EmitInterval = 0.025f,
				Lifetime = 0.55f,
				StartScale = 0.6f,
				EndScale = 1.5f,
			},
			Delivery = new VerticalMissileDeliveryDef
			{
				Speed = (Fixed64)260,
				LaunchSpeed = (Fixed64)16,
				TurnSpeed = (Fixed64)6.5,
				AscentDuration = (Fixed64)0.35,
				DiveDistance = (Fixed64)72,
				Lifetime = (Fixed64)3.5,
				HitRadius = (Fixed64)6,
			},
		});

		var missileTex = catalog.Get(missileId).TexturePath!.Value;
		var smokeTex = catalog.Get(missileId).Trail!.TexturePath!.Value;
		var missileAtlas = new UPath("/assets/base/Textures/Bullets/bullets.png");
		var smokeAtlas = new UPath("/assets/base/Textures/Effects/effects.png");
		_assets.Add(missileAtlas, new Texture(new Vector2u(18, 7)));
		_assets.Add(TextureData.NormalizeKey(missileTex), new TextureData("missile", missileAtlas, new Rectangle(0, 0, 18, 7), new RectangleF(0f, 0f, 1f, 1f)));
		_assets.Add(smokeAtlas, new Texture(new Vector2u(48, 12)));
		_assets.Add(TextureData.NormalizeKey(smokeTex), new TextureData("smokePuff", smokeAtlas, new Rectangle(0, 0, 48, 12), new RectangleF(0f, 0f, 1f, 1f)));

		using var world = new GameWorld(GameMap.Build(new Map(16, 16), content), content);
		world.Players.SetTeam(0, 0);
		world.Players.SetTeam(1, 1);

		var allyMissile = catalog.Get(missileId).CreateVerticalMissileEntity(
			world.World,
			new Vector2d((Fixed64)120, (Fixed64)100),
			Fixed64.Zero,
			ownerPlayerId: 0,
			sourceUnitId: UnitId.Invalid,
			ProjectileTarget.None,
			world.AllocateSimulationId());

		// Enemy missile hidden inside unexplored fog must not emit trail particles.
		catalog.Get(missileId).CreateVerticalMissileEntity(
			world.World,
			new Vector2d((Fixed64)400, (Fixed64)400),
			Fixed64.Zero,
			ownerPlayerId: 1,
			sourceUnitId: UnitId.Invalid,
			ProjectileTarget.None,
			world.AllocateSimulationId());

		var fog = FogOfWarService.GetOrCreate(world);
		fog.SetEnabled(world, true);

		var particles = new ParticleSystem(maxParticles: 64, seed: 7);
		var renderer = new ProjectileRenderer();
		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target, _assets, _fonts);

		batch.Begin();
		renderer.DrawProjectiles(batch, world, alpha: Fixed64.Zero, fog: fog, viewerPlayerId: 0, particles: particles, frameDelta: 0.05f);
		particles.Draw(batch, world, fog, viewerPlayerId: 0);
		batch.End();

		Assert.Equal(1, particles.ActiveCount);
		// 3 separate draw layers: shadow (18), smoke particle (19), missile (20).
		Assert.Equal(3, batch.DrawnSprites);
		Assert.Equal(3, target.VertexBatches.Count);
		Assert.Equal(0, target.VertexBatches[0].Vertices[0].Color.R); // shadow on layer 18
		Assert.Same(_assets.Get<Texture>(smokeAtlas), target.VertexBatches[1].States.Texture); // smoke batch on layer 19
		Assert.Equal((byte)255, target.VertexBatches[2].Vertices[0].Color.R); // missile on layer 20

		// Advance missile slightly and confirm additional trail puffs emit along trajectory.
		var tr = allyMissile.Get<TransformComponent>();
		tr.PreviousPosition = tr.Position;
		tr.Position = new Vector2d((Fixed64)140, (Fixed64)100);
		allyMissile.Set(tr);

		particles.Update(0.05f);
		target.VertexBatches.Clear();
		batch.Begin();
		renderer.DrawProjectiles(batch, world, alpha: Fixed64.Zero, fog: fog, viewerPlayerId: 0, particles: particles, frameDelta: 0.05f);
		particles.Draw(batch, world, fog, viewerPlayerId: 0);
		batch.End();

		Assert.True(particles.ActiveCount >= 2);
	}
}
