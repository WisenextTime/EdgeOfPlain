using System.IO;
using System.Numerics;
using System.Text;
using System.Text.Json;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Client.Utils;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Mods.Loading;
using SFML.Graphics;
using SFML.System;
using Xunit;
using Zio;

namespace EdgeOfPlain.Client.Tests;

public sealed class TerrainShaderTests
{
	[Theory]
	[InlineData("/Shaders/terrainTile.glsl")]
	[InlineData("/Shaders/waterTile.glsl")]
	[InlineData("/Shaders/lavaTile.glsl")]
	[InlineData("/Shaders/shoreOverlay.glsl")]
	public void TerrainShadersParseAndCompile(string shaderPath)
	{
		var path = new UPath(shaderPath);
		Assert.True(BaseAssets.Content.FileExists(path));

		var text = BaseAssets.Content.ReadAllText(path);
		using var parseStream = new MemoryStream(Encoding.UTF8.GetBytes(text));
		var sources = ShaderParser.ParseSources(parseStream);

		Assert.NotNull(sources.Vertex);
		Assert.NotNull(sources.Fragment);
		Assert.Null(sources.Geometry);
		Assert.Contains("u_zoom", sources.Fragment);
		Assert.Contains("v_worldPos", sources.Fragment);

		using var compileStream = new MemoryStream(Encoding.UTF8.GetBytes(text));
		using var shader = ShaderParser.ParseShader(compileStream);
		Assert.NotNull(shader);
	}

	[Fact]
	public void MapRenderPipelineBuildsTerrainOverlaysAndDrawsWithTimeUniform()
	{
		using var catalog = new ClientAssetCatalog();
		using var session = LoadSession(catalog);

		catalog.AttachReader(session.Assets);

		var mapJson = BaseAssets.Content.ReadAllText(new UPath("/Map/terrainShowcase.json"));
		var map = JsonSerializer.Deserialize<Map>(mapJson, session.Content.Schema.Options);
		var gameMap = GameMap.Build(map, session.Content);

		using var renderTexture = new RenderTexture(new Vector2u(256, 256));
		var target = new FakeRenderTarget { Size = new Vector2u(256, 256) };
		using var pipeline = new MapRenderPipeline(gameMap, target, catalog);

		Assert.True(pipeline.Renderers.Count >= 4);
		Assert.True(pipeline.OverlayPassCount > 0);

		var camera = new Camera2D(new Vector2(1024f, 1024f));
		pipeline.Begin(camera, 1.5f);
		pipeline.End();
	}

	private static EngineSession LoadSession(ClientAssetCatalog catalog)
		=> EngineHost.Load(new EngineHostOptions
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
				TextureLoader.Register(pipeline, files, assets, catalog);
			},
		});
}
