using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Arch.Core.Extensions;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Shaders;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Client.Utils;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods.Loading;
using FixedMathSharp;
using SFML.Graphics;
using SFML.System;
using Xunit;
using Zio;

using SfColor = SFML.Graphics.Color;

namespace EdgeOfPlain.Client.Tests;

public sealed class UnitRendererTests : IDisposable
{
	private readonly ClientAssetCatalog _assets = new();
	private readonly UiFonts _fonts = new();

	public void Dispose()
	{
		_assets.Dispose();
		_fonts.Dispose();
	}

	[Fact]
	public void FactionColorShaderRemapsMagentaPixelsAndPreservesOtherPixelsInSingleBatch()
	{
		using var shaderStream = BaseAssets.Content.OpenFile("/Shaders/factionColor.glsl", FileMode.Open, FileAccess.Read);
		var shader = ShaderParser.ParseShader(shaderStream);

		var sourcePixels = new SfColor[]
		{
			new(112, 16, 112, 255), // infantry shadow magenta
			new(180, 24, 180, 255), // infantry midtone magenta
			new(240, 84, 240, 255), // infantry highlight magenta
			new(76, 104, 78, 255),  // olive helmet (non-magenta)
			new(116, 150, 116, 255), // green highlight where r == b < g (must not match)
			new(128, 128, 128, 255), // neutral gray where r == g == b (must not match)
			new(22, 26, 32, 255),   // dark outline
			new(0, 0, 0, 0),        // transparent
		};

		using var image = new Image(new Vector2u((uint)sourcePixels.Length, 1));
		for (uint x = 0; x < sourcePixels.Length; x++)
			image.SetPixel(new Vector2u(x, 0), sourcePixels[x]);

		var texture = new Texture(image)
		{
			Smooth = false,
			Repeated = false,
		};

		var texturePath = new UPath("/assets/probe/Units/swatch");
		var atlasPath = new UPath("/assets/probe/Units/swatch.png");
		_assets.Add(atlasPath, texture);
		_assets.Add(
			TextureData.NormalizeKey(texturePath),
			new TextureData(
				"main",
				atlasPath,
				new Rectangle(0, 0, sourcePixels.Length, 1),
				new RectangleF(0f, 0f, 1f, 1f)));
		_assets.Add(UnitRenderer.FactionColorShaderPath, shader);

		using var renderTexture = new RenderTexture(new Vector2u(24, 4));
		renderTexture.Clear(SfColor.Transparent);

		var factions = new[]
		{
			ColorF.GetFactionColor(0),
			ColorF.GetFactionColor(1),
			ColorF.GetFactionColor(-1),
		};

		using var batch = new SpriteBatch(renderTexture, _assets, _fonts);
		batch.Begin();
		for (var i = 0; i < factions.Length; i++)
		{
			batch.Draw(
				new RenderMetadata
				{
					Texture = texturePath,
					Shader = UnitRenderer.FactionColorShaderPath,
					Layer = UnitRenderer.DefaultUnitLayer,
					Color = factions[i],
				},
				i * sourcePixels.Length,
				0f);
		}
		batch.End();
		renderTexture.Display();

		Assert.Equal(1, batch.DrawCalls);
		Assert.Equal(3, batch.DrawnSprites);

		using var result = renderTexture.Texture.CopyToImage();
		for (var spriteIndex = 0; spriteIndex < factions.Length; spriteIndex++)
		{
			var faction = factions[spriteIndex];
			var baseX = (uint)(spriteIndex * sourcePixels.Length);

			for (var px = 0; px < sourcePixels.Length; px++)
			{
				var src = sourcePixels[px];
				var actual = result.GetPixel(new Vector2u(baseX + (uint)px, 0));
				var isMagenta = px < 3;

				if (isMagenta)
				{
					var expectedR = RemapChannel(src.R, src.G, faction.R);
					var expectedG = RemapChannel(src.R, src.G, faction.G);
					var expectedB = RemapChannel(src.R, src.G, faction.B);

					Assert.InRange(Math.Abs(actual.R - expectedR), 0, 1);
					Assert.InRange(Math.Abs(actual.G - expectedG), 0, 1);
					Assert.InRange(Math.Abs(actual.B - expectedB), 0, 1);
					Assert.Equal(src.A, actual.A);
				}
				else
				{
					Assert.Equal(src.R, actual.R);
					Assert.Equal(src.G, actual.G);
					Assert.Equal(src.B, actual.B);
					Assert.Equal(src.A, actual.A);
				}
			}
		}
	}

	[Fact]
	public void UnitRendererBatchesAliveUnitsWithFactionShaderAndSkipsDeadUnits()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
			ConfigureAssets = static (assets, _) =>
			{
				assets.TryRegister(TextureOperatorBuilder.Build);
				assets.TryRegister(ShaderOperatorBuilder.Build);
			},
			ConfigureResourcePipeline = (pipeline, files, assets, _) =>
			{
				TextureLoader.Register(pipeline, files, assets, _assets);
			},
		});

		_assets.AttachReader(session.Assets);
		var expectedShader = _assets.Get<Shader>(UnitRenderer.FactionColorShaderPath);

		using var world = new GameWorld(GameMap.Build(new Map(16, 16), session.Content), session.Content);
		var unitDef = session.Content.Store.Resolve<EntityDef>("base:entity/nns-baseInfantry");

		SpawnUnit(world, unitDef, 64f, 64f, ownerPlayerId: -1);
		SpawnUnit(world, unitDef, 128f, 64f, ownerPlayerId: 0);
		SpawnUnit(world, unitDef, 192f, 64f, ownerPlayerId: 2);
		var dead = SpawnUnit(world, unitDef, 256f, 64f, ownerPlayerId: 1);
		dead.Set(new HealthComponent { Health = 0 });

		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target, _assets, _fonts);
		var renderer = new UnitRenderer();

		renderer.Draw(batch, world, camera: null, alpha: Fixed64.Zero);

		Assert.Equal(3, batch.DrawnSprites);
		Assert.Equal(1, batch.DrawCalls);

		var draw = Assert.Single(target.VertexBatches);
		Assert.NotNull(draw.States.Shader);
		Assert.Same(expectedShader, draw.States.Shader);
		Assert.Equal(18, draw.Vertices.Length);

		var drawnColors = new HashSet<ColorF>
		{
			ToColorF(draw.Vertices[0].Color),
			ToColorF(draw.Vertices[6].Color),
			ToColorF(draw.Vertices[12].Color),
		};

		Assert.Contains(ColorF.GetFactionColor(-1), drawnColors);
		Assert.Contains(ColorF.GetFactionColor(0), drawnColors);
		Assert.Contains(ColorF.GetFactionColor(2), drawnColors);
		Assert.DoesNotContain(ColorF.GetFactionColor(1), drawnColors);
	}

	[Fact]
	public void ShaderLoaderCollectsFactionColorShaderFromBaseAssets()
	{
		Assert.True(BaseAssets.Content.FileExists("/Shaders/factionColor.glsl"));

		var loader = new ShaderLoader();
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
			ConfigureResourcePipeline = (pipeline, _, _, _) =>
			{
				Assert.True(loader.Register(pipeline));
			},
		});

		var field = typeof(ShaderLoader).GetField("_pending", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
		var pending = (List<UPath>)field.GetValue(loader)!;
		var paths = pending.Select(static p => p.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);

		Assert.Contains("/assets/base/Shaders/defaultTile.glsl", paths);
		Assert.Contains("/assets/base/Shaders/randomTileColor.glsl", paths);
		Assert.Contains("/assets/base/Shaders/factionColor.glsl", paths);
	}

	private static Arch.Core.Entity SpawnUnit(GameWorld world, EntityDef def, float x, float y, int ownerPlayerId)
	{
		var pos = new Vector2d((Fixed64)x, (Fixed64)y);
		return world.SpawnEntity(def, new TransformComponent
		{
			Position = pos,
			PreviousPosition = pos,
		}, ownerPlayerId);
	}

	private static int RemapChannel(byte r, byte g, byte target)
	{
		var rn = r / 255f;
		var gn = g / 255f;
		var tn = target / 255f;
		return (int)MathF.Round((tn * (rn - gn) + gn) * 255f);
	}

	private static ColorF ToColorF(SfColor color) => new(color.R, color.G, color.B, color.A);
}
