using System;
using System.IO;
using System.Text;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Mods.Loading;
using Zio;
using Zio.FileSystems;

[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace EdgeOfPlain.Tests;

internal static class TestContent
{
	public static GameContent CreateDefault() => GameContent.CreateDefault();

	public static EngineSession CreateBaseSession(bool sealContent = true)
		=> EngineHost.Load(new EngineHostOptions
		{
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
			SealContent = sealContent,
			SealAssets = false,
			ComputeChecksum = false,
		});

	public static GameContent CreateBase(bool sealContent = true)
		=> CreateBaseSession(sealContent).Content;
}

internal sealed class TempDirectory : IDisposable
{
	public string Path { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "test-temp", Guid.NewGuid().ToString("N"));

	public TempDirectory() => Directory.CreateDirectory(Path);

	public string Write(string relative, string content)
	{
		var full = System.IO.Path.Combine(Path, relative);
		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
		File.WriteAllText(full, content);
		return full;
	}

	public void Dispose()
	{
		try
		{
			Directory.Delete(Path, true);
		}
		catch(IOException)
		{
		}
		catch(UnauthorizedAccessException)
		{
		}
	}
}

/// <summary>
/// Boots the global <see cref="FileIO"/> with throw-away directories and a memory backed
/// <c>/assets</c> mount. Tests are serialized, so the global mount table can be reset freely.
/// </summary>
internal sealed class GameIoScope : IDisposable
{
	public GameIoScope(bool mountAssets = true)
	{
		Files = new FileMountTable(Data.Path, Mods.Path);
		if (mountAssets) Files.Mount(FileMountTable.Assets, Assets);
		Reader = new AssetReader(Files.Root);
	}

	public TempDirectory Data { get; } = new();

	public TempDirectory Mods { get; } = new();

	public MemoryFileSystem Assets { get; } = new();

	public FileMountTable Files { get; }

	public AssetReader Reader { get; }

	public IFileSystem Root => Files.Root;

	public UPath this[string assetPath] => FileMountTable.Assets / assetPath.TrimStart('/');

	public void Dispose()
	{
		Files.Dispose();
		Assets.Dispose();
		Data.Dispose();
		Mods.Dispose();
	}
}

internal static class ZioTestExtensions
{
	/// <summary>Writes <paramref name="text"/> and creates the parent directory when it is missing.</summary>
	public static IFileSystem AddText(this IFileSystem fileSystem, UPath path, string text)
	{
		fileSystem.CreateParentDirectory(path);
		fileSystem.WriteAllText(path, text);
		return fileSystem;
	}

	public static IFileSystem AddText(this IFileSystem fileSystem, string relativePath, string text)
		=> fileSystem.AddText(TestPath.Of(relativePath), text);

	public static IFileSystem AddBytes(this IFileSystem fileSystem, string relativePath, byte[] content)
	{
		var path = TestPath.Of(relativePath);
		fileSystem.CreateParentDirectory(path);
		fileSystem.WriteAllBytes(path, content);
		return fileSystem;
	}

	/// <summary>Mounts a host directory as a standalone file system rooted at that directory.</summary>
	public static IFileSystem MountDirectory(string directory)
	{
		var physical = new PhysicalFileSystem();
		return physical.GetOrCreateSubFileSystem(physical.ConvertPathFromInternal(Path.GetFullPath(directory)));
	}
}

internal static class TestIcons
{
	public const string AtlasText = """
		[[sprite]]
		id = "heart"
		x = 0
		y = 0
		width = 12
		height = 12

		[[sprite]]
		id = "smile"
		x = 12
		y = 0
		width = 12
		height = 12
		""";

	public static void RegisterResourceOperator(AssetReader assets)
		=> assets.TryRegister(TextureAtlasOperatorBuilder.Build);
}

internal static class TestPath
{
	public static UPath Of(string relativePath) => new("/" + relativePath.Replace('\\', '/').TrimStart('/'));

	public static string ReadAllText(IFileSystem fileSystem, UPath path)
	{
		using var stream = fileSystem.OpenFile(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		using var reader = new StreamReader(stream, Encoding.UTF8, true);
		return reader.ReadToEnd();
	}
}