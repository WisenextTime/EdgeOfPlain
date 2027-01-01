using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using Xunit;
using Zio;
using Zio.FileSystems;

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
		var localization = new LocalizationStore();
		localization.SetLanguage("zh-CN");

		var error = Assert.Throws<ModLoadException>(() =>
			ModLoadOrder.Resolve([new TestMod(Info("ghost", ("missing", "1.0.0")))], localization));

		Assert.Contains("未注册", error.Message);
		Assert.Contains("missing", error.Message);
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

		var error = Assert.Throws<ModLoadException>(() => ModInitializer.Initialize([bad], GameContent.CreateDefault()));

		Assert.Equal("bad", error.ModId);
		Assert.Equal(ModLoadPhase.Initialization, error.Phase);
		Assert.IsType<InvalidOperationException>(error.InnerException);
	}

	[Fact]
	public void TwoEngineSessionsAreCompletelyIsolated()
	{
		var assetsA = new MemoryFileSystem();
		assetsA.AddText("/Bundlers/en.ftl", "greeting = Hello from A");
		assetsA.AddText("/Textures/Icons/emoji.atlas", TestIcons.AtlasText);

		var assetsB = new MemoryFileSystem();
		assetsB.AddText("/Bundlers/en.ftl", "greeting = Hello from B");
		assetsB.AddText("/Textures/Icons/emoji.atlas", TestIcons.AtlasText);

		using var sessionA = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = assetsA,
			BuiltInMods =
			[
				new BaseMod(),
				new TestMod(Info("alpha"), init: ctx => ctx.AddContent(new TerrainDef("alphaTile"))),
			],
			LoadModPackages = false,
			Language = "en",
		});

		using var sessionB = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = assetsB,
			BuiltInMods =
			[
				new BaseMod(),
				new TestMod(Info("beta"), init: ctx => ctx.AddContent(new TerrainDef("betaTile"))),
			],
			LoadModPackages = false,
			Language = "en",
		});

		Assert.NotNull(sessionA.Content.Store.Get<TerrainDef>("alphaTile"));
		Assert.Null(sessionA.Content.Store.Get<TerrainDef>("betaTile"));
		Assert.NotNull(sessionB.Content.Store.Get<TerrainDef>("betaTile"));
		Assert.Null(sessionB.Content.Store.Get<TerrainDef>("alphaTile"));
		Assert.Equal("Hello from A", sessionA.Content.Localization.GetMessage("greeting"));
		Assert.Equal("Hello from B", sessionB.Content.Localization.GetMessage("greeting"));
		Assert.NotEqual(sessionA.ModChecksum, sessionB.ModChecksum);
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
		File.WriteAllText(Path.Combine(baseDirectory, "Contents", "base.json"), """
		                                                                        {
		                                                                        	"type": "terrain",
		                                                                        	"id": "basedirt",
		                                                                        	"moveCost": 2
		                                                                        }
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

		var probeCalls = 0;
		UPath? probePath = null;
		string[] probeFiles = [];

		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = ZioTestExtensions.MountDirectory(baseDirectory),
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				["lib"] = ZioTestExtensions.MountDirectory(libDirectory),
				["app"] = ZioTestExtensions.MountDirectory(appDirectory),
			},
			DataDirectory = Path.Combine(root.Path, "data"),
			ModDirectory = Path.Combine(root.Path, "mods"),
			BuiltInMods =
			[
				new BaseMod(),
				new TestMod(Info("lib"), init: context => context.AddContent(new TerrainDef("libsand"))),
				new TestMod(Info("app", ("lib", "1.0.0")),
					init: context => context.AddContent(new TerrainDef("appstone"))),
			],
			LoadModPackages = false,
			ConfigureResourcePipeline = (pipeline, _, _, _) =>
			{
				pipeline.TryRegister("Probe", directory =>
				{
					probeCalls++;
					probePath = directory.Path;
					probeFiles = [.. directory.Files.Select(file => file.FullName)];
				});
			},
		});

		var lateRejected = false;
		try
		{
			session.Registry.Register(new TestMod(Info("late")), Info("late"));
		}
		catch (Exception)
		{
			lateRejected = true;
		}

		var hasEn = session.Content.Localization.TryGetBundle("en", out var enBundle);
		var hasEnHello = hasEn && enBundle.HasMessage("hello");
		var hasEnBye = hasEn && enBundle.HasMessage("bye");

		return new Pipeline(
			[.. session.LoadedMods.Select(mod => mod.ModInfo.Id)],
			session.Content.IsSealed,
			session.ModChecksum,
			null,
			session.Content.Store.Get("libsand") is not null,
			session.Content.Store.Get("appstone") is not null,
			session.Content.Store.Get("basedirt") is not null,
			lateRejected,
			session.Content.Schema.ByType.ContainsKey(typeof(TilesetDef))
			&& session.Content.Schema.ByType.ContainsKey(typeof(TileRendererDef)),
			probeCalls,
			probePath,
			probeFiles,
			session.Content.Commands.IsSealed,
			session.Content.Systems.IsSealed,
			hasEnHello,
			hasEnBye);
	}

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
