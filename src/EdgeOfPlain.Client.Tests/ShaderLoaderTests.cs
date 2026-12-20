using System;
using System.IO;
using EdgeOfPlain.Client.Resource.Shaders;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Mods;
using Xunit;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Client.Tests;

public sealed class ShaderLoaderTests : IDisposable
{
	private readonly TempDirectory _root = new();
	private readonly FileMountTable _files;
	private readonly ShaderLoader _loader = new();

	public ShaderLoaderTests()
	{
		_files = new FileMountTable(Path.Combine(_root.Path, "data"), Path.Combine(_root.Path, "mods"));
		_root.Write("Shaders/probe.shader", "#FRAG\nvoid main() { }");
	}

	public void Dispose()
	{
		_files.Dispose();
		_root.Dispose();
	}

	[Fact]
	public void LoadAllCollectsShaderFilesWithoutCompilingThem()
	{
		var assets = new ModFileSystem();
		assets.RegisterNamespace("probe", Mount(_root.Path));
		_files.Mount(FileMountTable.Assets, assets);

		var content = GameContent.CreateDefault();
		var reader = new AssetReader(_files.Root).RegisterDefaultOperators();
		var pipeline = new ModResourcePipeline(_files, reader, content);
		var registry = new ModRegistry();

		Assert.True(_loader.Register(pipeline));

		var mod = new ProbeMod(new ModInfo("probe", new Version(1, 0, 0)));
		registry.Register(mod, mod.ModInfo);
		pipeline.LoadAll([mod]);

		Assert.Equal(1, _loader.PendingCount);
	}

	private static IFileSystem Mount(string directory)
	{
		var physical = new PhysicalFileSystem();
		return physical.GetOrCreateSubFileSystem(physical.ConvertPathFromInternal(Path.GetFullPath(directory)));
	}

	private sealed class ProbeMod(ModInfo info) : Mod
	{
		public override ModInfo ModInfo => info;
	}
}