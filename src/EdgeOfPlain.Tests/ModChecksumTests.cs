using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Mods.Loading;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class ModChecksumTests
{
	private static readonly CommandRegistry _commands = new();

	private static string Compute(params ModPackage[] packages) => ModChecksum.Compute([], packages, _commands);

	[Fact]
	public void DigestIsStableForSameContent()
	{
		using var directory = new TempDirectory();
		var firstZip = ZipFactory.Create(directory, "first.zip",
			("mod.toml", ZipFactory.Manifest),
			("lib/a.dll", "code"));
		var secondZip = ZipFactory.Create(directory, "second.zip",
			("mod.toml", ZipFactory.Manifest),
			("lib/a.dll", "code"));
		using var first = ModPackage.Open(firstZip);
		using var second = ModPackage.Open(secondZip);

		var checksum = Compute(first);

		Assert.Matches("^[0-9A-F]{64}$", checksum);
		Assert.Equal(checksum, Compute(second));
	}

	[Fact]
	public void AssetOnlyPackageIsIgnored()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "asset.zip",
			("mod.toml", ZipFactory.Manifest),
			("Asset/a.txt", "asset"));
		using var package = ModPackage.Open(zip);

		Assert.False(package.HasAssemblies);
		Assert.Equal(Compute(), Compute(package));
	}

	[Fact]
	public void AssetOnlyPackagesWithDifferentContentShareDigest()
	{
		using var directory = new TempDirectory();
		var firstZip = ZipFactory.Create(directory, "first.zip",
			("mod.toml", "id = \"skinpack\"\nversion = \"1.0.0\"\nauthor = \"a\"\ndescription = \"\""),
			("Asset/a.txt", "first"));
		var secondZip = ZipFactory.Create(directory, "second.zip",
			("mod.toml", "id = \"otherpack\"\nversion = \"9.9.9\"\nauthor = \"b\"\ndescription = \"\""),
			("Asset/a.txt", "second"));
		using var first = ModPackage.Open(firstZip);
		using var second = ModPackage.Open(secondZip);

		Assert.Equal(Compute(first), Compute(second));
	}

	[Fact]
	public void PackageWithAssembliesChangesDigest()
	{
		using var directory = new TempDirectory();
		var zip = ZipFactory.Create(directory, "code.zip",
			("mod.toml", ZipFactory.Manifest),
			("lib/a.dll", "code"));
		using var package = ModPackage.Open(zip);

		Assert.True(package.HasAssemblies);
		Assert.NotEqual(Compute(), Compute(package));
	}

	[Fact]
	public void AssetsInsideCodePackageStillChangeDigest()
	{
		using var directory = new TempDirectory();
		var firstZip = ZipFactory.Create(directory, "first.zip",
			("mod.toml", ZipFactory.Manifest),
			("lib/a.dll", "code"),
			("Asset/a.txt", "first"));
		var secondZip = ZipFactory.Create(directory, "second.zip",
			("mod.toml", ZipFactory.Manifest),
			("lib/a.dll", "code"),
			("Asset/a.txt", "second"));
		using var first = ModPackage.Open(firstZip);
		using var second = ModPackage.Open(secondZip);

		Assert.NotEqual(Compute(first), Compute(second));
	}

	[Fact]
	public void ContentsOnlyPackageChangesDigest()
	{
		using var directory = new TempDirectory();
		var firstZip = ZipFactory.Create(directory, "first.zip",
			("mod.toml", ZipFactory.Manifest),
			("Asset/Contents/terrain.toml", "type = \"sand\""));
		var secondZip = ZipFactory.Create(directory, "second.zip",
			("mod.toml", ZipFactory.Manifest),
			("Asset/Contents/terrain.toml", "type = \"stone\""));
		using var first = ModPackage.Open(firstZip);
		using var second = ModPackage.Open(secondZip);

		Assert.True(first.HasContents);
		Assert.NotEqual(Compute(), Compute(first));
		Assert.NotEqual(Compute(first), Compute(second));
	}

	[Fact]
	public void DataFilesOutsideAssetStillChangeDigest()
	{
		using var directory = new TempDirectory();
		var firstZip = ZipFactory.Create(directory, "first.zip",
			("mod.toml", ZipFactory.Manifest),
			("lib/a.dll", "code"),
			("Data/terrain.toml", "type = \"sand\""));
		var secondZip = ZipFactory.Create(directory, "second.zip",
			("mod.toml", ZipFactory.Manifest),
			("lib/a.dll", "code"),
			("Data/terrain.toml", "type = \"stone\""));
		using var first = ModPackage.Open(firstZip);
		using var second = ModPackage.Open(secondZip);

		Assert.NotEqual(Compute(first), Compute(second));
	}
}
