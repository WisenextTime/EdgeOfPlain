using System;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Rendering.Particles;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Content.Base.Vision;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods.Loading;
using FixedMathSharp;
using SFML.Graphics;
using SFML.System;
using Xunit;
using Zio;

namespace EdgeOfPlain.Client.Tests;

public sealed class ParticleSystemTests : IDisposable
{
	private readonly ClientAssetCatalog _assets = new();
	private readonly UiFonts _fonts = new();

	public void Dispose()
	{
		_assets.Dispose();
		_fonts.Dispose();
	}

	private UPath RegisterSmokeSheet()
	{
		var atlasPath = new UPath("/assets/probe/Textures/Effects/effects.png");
		var spritePath = new UPath("/assets/probe/Textures/Effects/effects#smokePuff");
		_assets.Add(atlasPath, new Texture(new Vector2u(48, 12)));
		_assets.Add(
			TextureData.NormalizeKey(spritePath),
			new TextureData(
				"smokePuff",
				atlasPath,
				new Rectangle(0, 0, 48, 12),
				new RectangleF(0f, 0f, 1f, 1f)));
		return spritePath;
	}

	[Fact]
	public void UpdateIntegratesVelocityDragRotationAndExpiresParticles()
	{
		var tex = RegisterSmokeSheet();
		var system = new ParticleSystem(maxParticles: 16, seed: 1);

		system.Emit(new ParticleSpawn
		{
			Position = new Vector2(100f, 100f),
			Velocity = new Vector2(40f, 0f),
			Drag = 2f,
			Lifetime = 0.25f,
			Rotation = 0f,
			AngularVelocity = 1f,
			StartScale = 1f,
			EndScale = 2f,
			StartColor = ColorF.White,
			EndColor = ColorF.White.WithAlpha((byte)0),
			Texture = tex,
			BaseSize = new Vector2(12f, 12f),
			Layer = ParticleSystem.DefaultParticleLayer,
		});

		Assert.Equal(1, system.ActiveCount);

		system.Update(0.1f);
		Assert.Equal(1, system.ActiveCount);

		system.Update(0.1f);
		Assert.Equal(1, system.ActiveCount);

		// Reaches lifetime -> swap-removed cleanly.
		system.Update(0.1f);
		Assert.Equal(0, system.ActiveCount);
	}

	[Fact]
	public void DrawAdvancesSyncedAnimationFramesInterpolatesScaleAlphaAndCentersScaledOrigin()
	{
		var tex = RegisterSmokeSheet();
		var animation = SpriteAnimation.FromGrid(new Rectangle(0, 0, 12, 12), columns: 4, frameCount: 4, frameDuration: 0.1f, loop: false);
		var system = new ParticleSystem(maxParticles: 8, seed: 2);

		system.Emit(new ParticleSpawn
		{
			Position = new Vector2(100f, 100f),
			Velocity = Vector2.Zero,
			Lifetime = 0.4f,
			StartScale = 1f,
			EndScale = 2f,
			StartColor = new ColorF(255, 255, 255, 200),
			EndColor = new ColorF(255, 255, 255, 0),
			Texture = tex,
			Animation = animation,
			BaseSize = new Vector2(12f, 12f),
			Layer = ParticleSystem.DefaultParticleLayer,
			SyncAnimationToLifetime = true,
		});

		// Advance to t = 0.5 (frame index 2, scale = 1.5, alpha = 100).
		system.Update(0.1f);
		system.Update(0.1f);

		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target, _assets, _fonts);
		batch.Begin();
		system.Draw(batch);
		batch.End();

		Assert.Equal(1, batch.DrawnSprites);
		var verts = Assert.Single(target.VertexBatches).Vertices;
		Assert.Equal((byte)100, verts[0].Color.A);

		// Width = 12 * 1.5 = 18, centered around x = 100.
		var centerX = (verts[0].Position.X + verts[2].Position.X) * 0.5f;
		var centerY = (verts[0].Position.Y + verts[2].Position.Y) * 0.5f;
		Assert.Equal(100f, centerX, precision: 2);
		Assert.Equal(100f, centerY, precision: 2);
		Assert.Equal(18f, verts[2].Position.X - verts[0].Position.X, precision: 2);

		// Frame index 2 starts at u = 24px in the 48x12 sheet.
		Assert.Equal(24f, verts[0].TexCoords.X, precision: 2);
	}

	[Fact]
	public void EmitOverwritesOldestSlotWhenCapacityReached()
	{
		var tex = RegisterSmokeSheet();
		var system = new ParticleSystem(maxParticles: 3, seed: 3);

		for (var i = 0; i < 5; i++)
		{
			system.Emit(new ParticleSpawn
			{
				Position = new Vector2(i * 10f, 0f),
				Lifetime = 1f,
				StartScale = 1f,
				EndScale = 1f,
				StartColor = ColorF.White,
				EndColor = ColorF.White,
				Texture = tex,
				Layer = ParticleSystem.DefaultParticleLayer,
			});
		}

		Assert.Equal(3, system.ActiveCount);
		Assert.Equal(3, system.Capacity);
	}

	[Fact]
	public void DrawCullsParticlesHiddenInFogUnlessIgnored()
	{
		var tex = RegisterSmokeSheet();
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
		});

		using var world = new GameWorld(GameMap.Build(new Map(16, 16), session.Content), session.Content);
		world.Players.SetTeam(0, 0);
		var fog = FogOfWarService.GetOrCreate(world);
		fog.SetEnabled(world, true);

		var system = new ParticleSystem(maxParticles: 8, seed: 4);
		system.Emit(new ParticleSpawn
		{
			Position = new Vector2(200f, 200f),
			Lifetime = 1f,
			StartScale = 1f,
			EndScale = 1f,
			StartColor = ColorF.White,
			EndColor = ColorF.White,
			Texture = tex,
			BaseSize = new Vector2(12f, 12f),
			Layer = ParticleSystem.DefaultParticleLayer,
			IgnoreFogOfWar = false,
		});
		system.Emit(new ParticleSpawn
		{
			Position = new Vector2(200f, 200f),
			Lifetime = 1f,
			StartScale = 1f,
			EndScale = 1f,
			StartColor = ColorF.White,
			EndColor = ColorF.White,
			Texture = tex,
			BaseSize = new Vector2(12f, 12f),
			Layer = ParticleSystem.DefaultParticleLayer,
			IgnoreFogOfWar = true,
		});

		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target, _assets, _fonts);
		batch.Begin();
		system.Draw(batch, world, fog, viewerPlayerId: 0);
		batch.End();

		Assert.Equal(1, batch.DrawnSprites);
	}
}
