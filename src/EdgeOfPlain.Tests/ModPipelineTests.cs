using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using EdgeOfPlain.Core;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using Xunit;
using Zio;

namespace EdgeOfPlain.Tests;

public sealed class ModPipelineTests
{
	private static readonly Lock _gate = new();
	private static Pipeline? _pipeline;

	private static Pipeline Run()
	{
		lock (_gate)
		{
			return _pipeline ??= Execute();
		}
	}

	[Fact]
	public void LoadSucceedsWithoutError()
	{
		var pipeline = Run();

		Assert.Null(pipeline.Error);
		Assert.True(pipeline.IsLoaded);
		Assert.Matches("^[0-9A-F]{64}$", pipeline.Checksum);
	}

	[Fact]
	public void LoadsCoreModThenDependencyOrder()
	{
		var pipeline = Run();

		Assert.Equal(new[] { "base", "lib", "app" }, pipeline.LoadedIds);
	}

	[Fact]
	public void ContentOfLoadedModsIsAvailable()
	{
		var pipeline = Run();

		Assert.True(pipeline.HasLibSand);
		Assert.True(pipeline.HasAppStone);
	}

	[Fact]
	public void TomlContentInContentsFolderIsLoaded()
	{
		var pipeline = Run();

		Assert.True(pipeline.HasBaseTomlContent);
	}

	[Fact]
	public void BuiltInContentTypesAreRegistered()
	{
		var pipeline = Run();

		Assert.True(pipeline.HasBuiltInContentTypes);
	}

	[Fact]
	public void RegistrationAfterLoadIsRejected()
	{
		var pipeline = Run();

		Assert.True(pipeline.RejectsLateRegistration);
	}

	[Fact]
	public void ResourceLoaderReceivesOneDirectoryAtATime()
	{
		var pipeline = Run();

		Assert.Equal(1, pipeline.ProbeCalls);
		Assert.EndsWith("/base/Probe/Tiles", pipeline.ProbePath?.FullName);
		Assert.Equal(2, pipeline.ProbeFiles.Length);
		Assert.All(pipeline.ProbeFiles, file => Assert.Contains("base/Probe/Tiles/", file));
	}

	[Fact]
	public void CommandRegistryIsSealedAfterLoading()
	{
		var pipeline = Run();

		Assert.True(pipeline.CommandRegistryIsSealed);
		Assert.True(pipeline.SystemRegistryIsSealed);
	}

	[Fact]
	public void LocalizationFilesInBundlersFolderAreMerged()
	{
		var pipeline = Run();

		Assert.Null(pipeline.Error);
		Assert.True(pipeline.HasEnHello);
		Assert.True(pipeline.HasEnBye);
	}

	[Fact]
	public void MissingDependencyIsFatal()
	{
		var error = Assert.Throws<ModLoadException>(() =>
			ModLoadOrder.Resolve([new TestMod(Info("ghost", ("missing", "1.0.0")))]));

		Assert.Equal("ghost", error.ModId);
		Assert.Equal(ModLoadPhase.Initialization, error.Phase);
		Assert.Contains("missing", error.Message);
	}

	[Fact]
	public void DependencyCycleIsFatal()
	{
		var error = Assert.Throws<ModLoadException>(() => ModLoadOrder.Resolve(
		[
			new TestMod(Info("cyc1", ("cyc2", "1.0.0"))),
			new TestMod(Info("cyc2", ("cyc1", "1.0.0"))),
		]));

		Assert.Null(error.ModId);
		Assert.Equal(ModLoadPhase.Initialization, error.Phase);
		Assert.Contains("cyc1", error.Message);
		Assert.Contains("cyc2", error.Message);
	}

	[Fact]
	public void ModLoadErrorsUseTheCurrentLanguage()
	{
		var previous = Globals.Language;

		try
		{
			BundlersManager.SetLanguage("zh-CN");

			var error = Assert.Throws<ModLoadException>(() =>
				ModLoadOrder.Resolve([new TestMod(Info("ghost", ("missing", "1.0.0")))]));

			Assert.Contains("未注册", error.Message);
			Assert.Contains("missing", error.Message);
		}
		finally
		{
			Globals.Language = previous;
		}
	}

	[Fact]
	public void VersionMismatchIsFatal()
	{
		var error = Assert.Throws<ModLoadException>(() => ModLoadOrder.Resolve(
		[
			new TestMod(Info("lib")),
			new TestMod(Info("oldapp", ("lib", "2.0.0"))),
		]));

		Assert.Equal("oldapp", error.ModId);
		Assert.Equal(ModLoadPhase.Initialization, error.Phase);
		Assert.Contains("2.0.0", error.Message);
	}

	[Fact]
	public void ModInitializationFailureIsFatal()
	{
		var bad = new TestMod(Info("bad"), init: _ => throw new InvalidOperationException("boom"));

		var error = Assert.Throws<ModLoadException>(() => ModInitializer.Initialize([bad]));

		Assert.Equal("bad", error.ModId);
		Assert.Equal(ModLoadPhase.Initialization, error.Phase);
		Assert.IsType<InvalidOperationException>(error.InnerException);
	}

	private static Pipeline Execute()
	{
		using var root = new TempDirectory();
		var baseDirectory = Path.Combine(root.Path, "base");
		var libDirectory = Path.Combine(root.Path, "lib");
		var appDirectory = Path.Combine(root.Path, "app");

		Directory.CreateDirectory(Path.Combine(baseDirectory, "Contents"));
		Directory.CreateDirectory(Path.Combine(libDirectory, "Contents"));
		Directory.CreateDirectory(Path.Combine(appDirectory, "Contents"));
		File.WriteAllText(Path.Combine(baseDirectory, "Contents", "base.toml"), """
		                                                                        type = "terrain"
		                                                                        id = "basedirt"
		                                                                        moveCost = 2
		                                                                        """);
		Directory.CreateDirectory(Path.Combine(baseDirectory, "Probe", "Tiles"));
		File.WriteAllText(Path.Combine(baseDirectory, "Probe", "Tiles", "a.txt"), "a");
		File.WriteAllText(Path.Combine(baseDirectory, "Probe", "Tiles", "b.txt"), "b");
		Directory.CreateDirectory(Path.Combine(baseDirectory, "Bundlers"));
		File.WriteAllText(Path.Combine(baseDirectory, "Bundlers", "en.ftl"), "hello = Hello from base");
		Directory.CreateDirectory(Path.Combine(libDirectory, "Bundlers"));
		File.WriteAllText(Path.Combine(libDirectory, "Bundlers", "en.ftl"), "bye = Goodbye from lib");
		Directory.CreateDirectory(Path.Combine(baseDirectory, "Textures", "Icons"));
		File.WriteAllText(Path.Combine(baseDirectory, "Textures", "Icons", "emoji.atlas"), TestIcons.AtlasText);

		try
		{
			ContentStore.Reset();
			ContentTypeRegistry.Reset();
			ContentSerializer.ResetOptions();
			BundlersManager.Reset();
			CommandRegistry.Reset();
			SystemRegistry.Reset();
			BlueprintManager.Reset();
			AssetsManager.Clear();
			AssetsManager.RegisterResourceOperator(TextOperatorBuilder.Build);
			AssetsManager.RegisterResourceOperator(TextureAtlasOperatorBuilder.Build);
			IconManager.Reset();

			FileIO.Reset();
			FileIO.Initialize(Path.Combine(root.Path, "data"), Path.Combine(root.Path, "mods"));

			var assets = new ModFileSystem();
			assets.RegisterNamespace("base", ZioTestExtensions.MountDirectory(baseDirectory));
			assets.RegisterNamespace("lib", ZioTestExtensions.MountDirectory(libDirectory));
			assets.RegisterNamespace("app", ZioTestExtensions.MountDirectory(appDirectory));
			FileIO.Mount(FileIO.Assets, assets);

			var leftover = new List<Mod>(ModRegistry.RegisteredMods);
			foreach (var registered in leftover) ModRegistry.Unregister(registered);

			Register(new TestMod(Info("lib"), init: context => context.AddContent(new TerrainDef("libsand"))));
			Register(new TestMod(Info("app", ("lib", "1.0.0")),
				init: context => context.AddContent(new TerrainDef("appstone"))));

			var probeCalls = 0;
			UPath? probePath = null;
			string[] probeFiles = [];
			ModResourceLoader.TryRegister("Probe", directory =>
			{
				probeCalls++;
				probePath = directory.Path;
				probeFiles = [.. directory.Files.Select(file => file.FullName)];
			});

			Exception? error = null;
			try
			{
				ModLoader.LoadRegistered();
			}
			catch(Exception exception)
			{
				error = exception;
			}

			var lateRejected = false;
			try
			{
				Register(new TestMod(Info("late")));
			}
			catch(Exception)
			{
				lateRejected = true;
			}

			var commandRegistryIsSealed = CommandRegistry.IsSealed;
			var systemRegistryIsSealed = SystemRegistry.IsSealed;
			var hasEn = BundlersManager.TryGetBundle("en", out var enBundle);
			var hasEnHello = hasEn && enBundle.HasMessage("hello");
			var hasEnBye = hasEn && enBundle.HasMessage("bye");

			return new Pipeline(
				[.. ModLoader.LoadedMods.Select(mod => mod.ModInfo.Id)],
				ModLoader.IsLoaded,
				Globals.ModChecksum,
				error,
				ContentStore.Get("libsand") is not null,
				ContentStore.Get("appstone") is not null,
				ContentStore.Get("basedirt") is not null,
				lateRejected,
				ContentTypeRegistry.ByType.ContainsKey(typeof(TilesetDef))
				&& ContentTypeRegistry.ByType.ContainsKey(typeof(TileRendererDef)),
				probeCalls,
				probePath,
				probeFiles,
				commandRegistryIsSealed,
				systemRegistryIsSealed,
				hasEnHello,
				hasEnBye);
		}
		finally
		{
			ContentStore.Reset();
			ContentTypeRegistry.Reset();
			ContentSerializer.ResetOptions();
			BundlersManager.Reset();
			CommandRegistry.Reset();
			SystemRegistry.Reset();
			BlueprintManager.Reset();
			AssetsManager.Clear();
			IconManager.Reset();
			FileIO.Reset();
		}
	}

	private static void Register(Mod mod) => ModRegistry.Register(mod, mod.ModInfo);

	private static ModInfo Info(string id, params (string Id, string MinVersion)[] dependencies)
		=> new(
			id,
			new Version(1, 0, 0),
			"tests",
			"",
			[.. dependencies.Select(dependency => new ModDependenceInfo(dependency.Id, Version.Parse(dependency.MinVersion)))]);

	private sealed record Pipeline(
		string[] LoadedIds,
		bool IsLoaded,
		string? Checksum,
		Exception? Error,
		bool HasLibSand,
		bool HasAppStone,
		bool HasBaseTomlContent,
		bool RejectsLateRegistration,
		bool HasBuiltInContentTypes,
		int ProbeCalls,
		UPath? ProbePath,
		string[] ProbeFiles,
		bool CommandRegistryIsSealed,
		bool SystemRegistryIsSealed,
		bool HasEnHello,
		bool HasEnBye);

	private sealed class TestMod(ModInfo info, Type[]? types = null, Action<ModContext>? init = null) : Mod
	{
		public override ModInfo ModInfo => info;

		public override Type[]? RegisterTypes { get; protected set; } = types;

		public override void InitMod(ModContext context) => init?.Invoke(context);
	}
}
