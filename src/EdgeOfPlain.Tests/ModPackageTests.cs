using System;
using System.IO;
using System.IO.Compression;
using EdgeOfPlain.Core.Mods.Loading;
using Xunit;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Tests;

internal static class ZipFactory
{
	public static string Create(TempDirectory directory, string fileName, params (string Name, string Content)[] entries)
	{
		var path = Path.Combine(directory.Path, fileName);
		using var stream = File.Create(path);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

		foreach (var (name, content) in entries)
		{
			var entry = archive.CreateEntry(name);
			using var writer = new StreamWriter(entry.Open());
			writer.Write(content);
		}

		return path;
	}

	public const string Manifest = """
	                               id = "CoolMod"
	                               version = "1.2.3"
	                               author = "tester"
	                               description = "test mod"
	                               """;
}

public sealed class ModPackageTests
{
	[Fact]
	public void Open_ReadsManifestAndAssets()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Asset/a.txt", "asset"));

		using var package = ModPackage.Open(zip);

		Assert.Equal("coolmod", package.ModId);
		Assert.True(package.HasAssets);
		Assert.False(package.HasAssemblies);
		Assert.False(package.HasContents);
		Assert.False(package.ContributesToChecksum);
		Assert.Equal("asset", package.Assets.ReadAllText(new UPath("/a.txt")));
		Assert.NotNull(package.Info);
		Assert.Equal("1.2.3", package.Info!.Value.Version.ToString());
	}

	[Fact]
	public void Open_MissingManifest_Throws()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip", ("Asset/a.txt", "asset"));

		Assert.Throws<InvalidDataException>(() => ModPackage.Open(zip));
	}

	[Fact]
	public void Open_ReservedId_Throws()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip", ("mod.toml", "id = \"base\"\nversion = \"1.0.0\""));

		Assert.Throws<InvalidDataException>(() => ModPackage.Open(zip));
	}

	[Fact]
	public void Open_ExplicitIdOverridesManifest()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip", ("mod.toml", ZipFactory.Manifest));

		using var package = ModPackage.Open(zip, "Chosen");

		Assert.Equal("chosen", package.ModId);
	}

	[Fact]
	public void Open_DetectsAssemblies()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("lib/a.dll", "fake"));

		using var package = ModPackage.Open(zip);

		Assert.True(package.HasAssemblies);
	}

	[Fact]
	public void Open_DetectsContentsDirectory()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Asset/Contents/terrain.json", """{ "type": "sand" }"""));

		using var package = ModPackage.Open(zip);

		Assert.True(package.HasContents);
		Assert.True(package.HasChecksumRelevantDirectories);
		Assert.False(package.HasAssemblies);
		Assert.True(package.ContributesToChecksum);
	}

	[Fact]
	public void Open_RootLevelContentsIsNotAContentDirectory()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Contents/terrain.json", """{ "type": "sand" }"""));

		using var package = ModPackage.Open(zip);

		Assert.False(package.HasContents);
		Assert.False(package.ContributesToChecksum);
	}

	[Fact]
	public void Open_DetectsContentsInOverriderDirectory()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Overrider/base/Contents/terrain.json", """{ "type": "sand" }"""));

		using var package = ModPackage.Open(zip);

		Assert.False(package.HasAssets);
		Assert.False(package.HasAssemblies);
		Assert.True(package.HasContents);
		Assert.True(package.ContributesToChecksum);
		Assert.True(package.Overriders["base"].DirectoryExists(new UPath("/Contents")));
	}

	[Fact]
	public void Open_OverriderWithoutContentsDoesNotContribute()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Overrider/base/a.txt", "override"));

		using var package = ModPackage.Open(zip);

		Assert.False(package.HasContents);
		Assert.False(package.ContributesToChecksum);
	}

	[Fact]
	public void Open_ChecksumExemptDirectoriesOnly_DoesNotContribute()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Asset/Bundlers/zh-CN.ftl", "key = value"),
			("Asset/Textures/a.png", "png"),
			("Asset/Shaders/a.frag", "glsl"),
			("Asset/Themes/custom.toml", "basePath = \"/\""),
			("Asset/UI/hud.ui.xml", "<Ui />"));

		using var package = ModPackage.Open(zip);

		Assert.False(package.HasAssemblies);
		Assert.False(package.HasClientAssemblies);
		Assert.False(package.HasContents);
		Assert.False(package.HasChecksumRelevantDirectories);
		Assert.False(package.ContributesToChecksum);
	}

	[Fact]
	public void Open_ClientAssembliesOnly_SetsHasClientAssembliesWithoutChecksumContribution()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "client-only.zip",
			("mod.toml", ZipFactory.Manifest),
			("Client/MyMod.Client.dll", "fake"),
			("Asset/Themes/custom.toml", "basePath = \"/\""),
			("Asset/UI/hud.ui.xml", "<Ui />"));

		using var package = ModPackage.Open(zip);

		Assert.False(package.HasAssemblies);
		Assert.True(package.HasClientAssemblies);
		Assert.False(package.HasContents);
		Assert.False(package.HasChecksumRelevantDirectories);
		Assert.False(package.ContributesToChecksum);
	}

	[Fact]
	public void Open_CustomLoaderDirectory_Contributes()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Asset/Data/units.ini", "[unit]"));

		using var package = ModPackage.Open(zip);

		Assert.True(package.HasChecksumRelevantDirectories);
		Assert.False(package.HasContents);
		Assert.True(package.ContributesToChecksum);
	}

	[Fact]
	public void Open_MixedDirectories_ContributeWhenAnyIsNotExempt()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Asset/textures/a.png", "png"),
			("Asset/Probe/units.ini", "[unit]"));

		using var package = ModPackage.Open(zip);

		Assert.True(package.HasChecksumRelevantDirectories);
		Assert.True(package.ContributesToChecksum);
	}

	[Fact]
	public void Open_OverriderDirectoriesAreDetectedIndependently()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Overrider/base/a.txt", "override"));

		using var package = ModPackage.Open(zip);

		Assert.Empty(package.Assets.EnumerateDirectories(UPath.Root, "*", SearchOption.TopDirectoryOnly));
		Assert.False(package.HasChecksumRelevantDirectories);
		Assert.False(package.HasContents);
		Assert.False(package.ContributesToChecksum);
	}

	[Fact]
	public void Open_WithoutAssetDirectory_HasNoAssets()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip", ("mod.toml", ZipFactory.Manifest), ("other/a.txt", "x"));

		using var package = ModPackage.Open(zip);

		Assert.False(package.HasAssets);
		Assert.Empty(package.Assets.EnumerateFiles(UPath.Root, "*", SearchOption.AllDirectories));
	}

	[Fact]
	public void Open_MapsOverriderDirectories()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Overrider/base/a.txt", "override"));

		using var package = ModPackage.Open(zip);

		Assert.True(package.Overriders.ContainsKey("base"));
		Assert.Equal("override", package.Overriders["base"].ReadAllText(new UPath("/a.txt")));
	}

	[Fact]
	public void Open_UnknownModIdMustComeFromManifest()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip", ("mod.toml", ZipFactory.Manifest));

		using var package = ModPackage.Open(zip);

		Assert.Equal("coolmod", package.ModId);
	}
}

public sealed class ModExtractorTests
{
	private static readonly UPath _cacheRoot = new("/cache");

	[Fact]
	public void Extract_CopiesManagedFilesAndWritesMarker()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("lib/a.dll", "fake"),
			("Asset/a.txt", "asset"));
		using var cache = ZioTestExtensions.MountDirectory(directory.Path);
		using var package = ModPackage.Open(zip);

		var extracted = ModExtractor.Extract(package, cache, _cacheRoot);

		Assert.NotNull(extracted);
		Assert.True(File.Exists(Path.Combine(extracted, "lib", "a.dll")));
		Assert.False(File.Exists(Path.Combine(extracted, "Asset", "a.txt")));
		Assert.Equal(extracted, ModExtractor.Extract(package, cache, _cacheRoot));
	}

	[Fact]
	public void Extract_WithoutManagedFiles_ReturnsNull()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("Asset/a.txt", "asset"));
		using var cache = ZioTestExtensions.MountDirectory(directory.Path);
		using var package = ModPackage.Open(zip);

		Assert.Null(ModExtractor.Extract(package, cache, _cacheRoot));
	}

	[Fact]
	public void Extract_RequiresPhysicalCacheRoot()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "a.zip",
			("mod.toml", ZipFactory.Manifest),
			("a.dll", "fake"));
		using var cache = new MemoryFileSystem();
		using var package = ModPackage.Open(zip);

		Assert.Throws<InvalidOperationException>(() => ModExtractor.Extract(package, cache, _cacheRoot));
	}
}