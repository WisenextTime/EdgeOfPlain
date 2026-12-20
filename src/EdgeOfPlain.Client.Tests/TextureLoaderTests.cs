using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Mods;
using Xunit;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Client.Tests;

public sealed class TextureLoaderTests : IDisposable
{
	private const string Namespace = "probe";
	private static readonly UPath _directory = new($"/assets/{Namespace}/Textures/Tiles");

	private readonly TempDirectory _root = new();
	private readonly FileMountTable _files;
	private readonly AssetReader _assets;
	private readonly ClientAssetCatalog _catalog;

	public TextureLoaderTests()
	{
		_files = new FileMountTable(Path.Combine(_root.Path, "data"), Path.Combine(_root.Path, "mods"));

		_root.Write("Textures/Tiles/Test.png", TestAssets.OnePixelPng());
		_root.Write("Textures/Tiles/Test.atlas", TestAssets.OnePixelAtlas);

		_assets = new AssetReader(_files.Root);
		_assets.Register(ImageOperatorBuilder.Build);
		_assets.Register(TextureAtlasOperatorBuilder.Build);
		_catalog = new ClientAssetCatalog(_assets);

		var assets = new ModFileSystem();
		assets.RegisterNamespace(Namespace, Mount(_root.Path));
		_files.Mount(FileMountTable.Assets, assets);
	}

	public void Dispose()
	{
		_catalog.Dispose();
		_files.Dispose();
		_root.Dispose();
	}

	[Fact]
	public void LoadBuildsTextureDataFromPngAndAtlas()
	{
		TextureLoader.Load(CreateDirectory(), _files, _assets, _catalog);

		var key = TextureData.MakeKey($"{_directory}/Test", "main");

		Assert.True(_catalog.TryGet<TextureData>(key, out var data));
		Assert.Equal("main", data.SpriteId);
		Assert.Equal(new Rectangle(0, 0, 1, 1), data.Source);
		Assert.Equal(new RectangleF(0, 0, 1, 1), data.Uv);
		Assert.Single(_catalog.Textures);
	}

	private static IFileSystem Mount(string directory)
	{
		var physical = new PhysicalFileSystem();
		return physical.GetOrCreateSubFileSystem(physical.ConvertPathFromInternal(Path.GetFullPath(directory)));
	}

	[Fact]
	public void LoadCreatesMainSpriteForImageWithoutAtlas()
	{
		_root.Write("Textures/Tiles/Solo.png", TestAssets.OnePixelPng());

		TextureLoader.Load(CreateDirectory($"{_directory}/Solo.png"), _files, _assets, _catalog);

		var key = TextureData.MakeKey($"{_directory}/Solo", "main");

		Assert.True(_catalog.TryGet<TextureData>(key, out var data));
		Assert.Equal("main", data.SpriteId);
		Assert.Equal($"{_directory}/Solo.png", data.TexturePath.FullName);
		Assert.Equal(new Rectangle(0, 0, 1, 1), data.Source);
		Assert.Equal(new RectangleF(0, 0, 1, 1), data.Uv);
	}

	[Fact]
	public void LoadReadsThePngsListedAsPages()
	{
		_root.Write("Textures/Tiles/Paged_0.png", TestAssets.OnePixelPng());
		_root.Write("Textures/Tiles/Paged_1.png", TestAssets.OnePixelPng());
		_root.Write("Textures/Tiles/Paged.atlas", """
		                                          pages = ["Paged_0.png", "Paged_1.png"]

		                                          [[sprite]]
		                                          id = "left"
		                                          x = 0
		                                          y = 0
		                                          width = 1
		                                          height = 1

		                                          [[sprite]]
		                                          id = "right"
		                                          page = 1
		                                          x = 0
		                                          y = 0
		                                          width = 1
		                                          height = 1
		                                          """);

		TextureLoader.Load(CreateDirectory(
			$"{_directory}/Paged_0.png",
			$"{_directory}/Paged_1.png",
			$"{_directory}/Paged.atlas"), _files, _assets, _catalog);

		Assert.True(_catalog.TryGet<TextureData>(TextureData.MakeKey($"{_directory}/Paged", "left"), out var left));
		Assert.Equal($"{_directory}/Paged_0.png", left.TexturePath.FullName);
		Assert.Equal(new Rectangle(0, 0, 1, 1), left.Source);

		Assert.True(_catalog.TryGet<TextureData>(TextureData.MakeKey($"{_directory}/Paged", "right"), out var right));
		Assert.Equal($"{_directory}/Paged_1.png", right.TexturePath.FullName);

		Assert.False(_catalog.TryGet<TextureData>(TextureData.MakeKey($"{_directory}/Paged_0", "main"), out _));
		Assert.False(_catalog.TryGet<TextureData>(TextureData.MakeKey($"{_directory}/Paged_1", "main"), out _));
	}

	[Fact]
	public void LoadSkipsAtlasWhosePageIsMissing()
	{
		_root.Write("Textures/Tiles/Broken.atlas", """
		                                          pages = ["Missing.png"]

		                                          [[sprite]]
		                                          id = "main"
		                                          x = 0
		                                          y = 0
		                                          width = 1
		                                          height = 1
		                                          """);

		TextureLoader.Load(CreateDirectory($"{_directory}/Broken.atlas"), _files, _assets, _catalog);

		Assert.False(_catalog.TryGet<TextureData>(TextureData.MakeKey($"{_directory}/Broken", "main"), out _));
	}

	[Fact]
	public void LoadSkipsSpritesThatReferenceUnknownPages()
	{
		_root.Write("Textures/Tiles/OutOfRange_0.png", TestAssets.OnePixelPng());
		_root.Write("Textures/Tiles/OutOfRange.atlas", """
		                                              pages = ["OutOfRange_0.png"]

		                                              [[sprite]]
		                                              id = "bad"
		                                              page = 2
		                                              x = 0
		                                              y = 0
		                                              width = 1
		                                              height = 1
		                                              """);

		TextureLoader.Load(CreateDirectory(
			$"{_directory}/OutOfRange_0.png",
			$"{_directory}/OutOfRange.atlas"), _files, _assets, _catalog);

		Assert.False(_catalog.TryGet<TextureData>(TextureData.MakeKey($"{_directory}/OutOfRange", "bad"), out _));
		Assert.False(_catalog.TryGet<TextureData>(TextureData.MakeKey($"{_directory}/OutOfRange_0", "main"), out _));
	}

	[Fact]
	public void LoadSkipsAtlasesWhenTheDirectoryHasNoPng()
	{
		var directory = new UPath($"/assets/{Namespace}/Textures/Atlases");
		_root.Write("Textures/Atlases/Only.atlas", TestAssets.OnePixelAtlas);

		TextureLoader.Load(new ModResourceDirectory(
			directory,
			new ModInfo(Namespace, new Version(1, 0, 0)),
			[$"{directory}/Only.atlas"]), _files, _assets, _catalog);

		Assert.Empty(_catalog.Textures);
	}

	private static ModResourceDirectory CreateDirectory(params string[] additionalFiles)
	{
		var files = new List<UPath>
		{
			$"{_directory}/Test.png",
			$"{_directory}/Test.atlas",
		};

		foreach (var file in additionalFiles) files.Add(file);

		return new ModResourceDirectory(
			_directory,
			new ModInfo(Namespace, new Version(1, 0, 0)),
			files);
	}
}