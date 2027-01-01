using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class ModPackageEndToEndTests
{
	[Fact]
	public void ZipPackagesDiscoverSortInitializeLoadContentAndReleaseHandles()
	{
		var root = CreateTempRoot();
		try
		{
			var dataDir = Path.Combine(root, "data");
			var modDir = Path.Combine(root, "mods");
			Directory.CreateDirectory(dataDir);
			Directory.CreateDirectory(modDir);

			var depDll = Path.Combine(root, "DepMod.dll");
			EmitModAssembly(depDll, "DepMod", "DepMod.Entry", throwInCtor: false);

			CreateZip(Path.Combine(modDir, "a_app.zip"), new Dictionary<string, byte[]>
			{
				["mod.toml"] = Utf8("""
					id = "app"
					version = "1.0.0"
					[[dependence]]
					id = "dep"
					version = "1.0.0"
					"""),
				["Asset/Contents/item.json"] = Utf8("""
					{
						"type": "testZipDef",
						"id": "app_item",
						"label": "from-app"
					}
					"""),
				["Asset/Bundlers/en.ftl"] = Utf8("app-greeting = Hello from app"),
			});

			CreateZip(Path.Combine(modDir, "z_dep.zip"), new Dictionary<string, byte[]>
			{
				["mod.toml"] = Utf8("""
					id = "dep"
					version = "1.0.0"
					"""),
				["DepMod.dll"] = File.ReadAllBytes(depDll),
				["Asset/Contents/item.json"] = Utf8("""
					{
						"type": "testZipDef",
						"id": "dep_item",
						"label": "from-dep"
					}
					"""),
				["Asset/Bundlers/en.ftl"] = Utf8("dep-greeting = Hello from dep"),
			});

			RunHappyPathZipSession(dataDir, modDir);

			// All .zip package handles must be released immediately on Dispose().
			Directory.Delete(modDir, recursive: true);
			Assert.False(Directory.Exists(modDir));
			DeleteAfterCollect(root);
			Assert.False(Directory.Exists(root));
		}
		finally
		{
			TryDelete(root);
		}
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	private static void RunHappyPathZipSession(string dataDir, string modDir)
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			DataDirectory = dataDir,
			ModDirectory = modDir,
			PrimaryModId = null,
			ConfigureAssets = static (_, schema) => schema.RegisterType<TestZipDef>(),
		});
		Assert.Equal(["dep", "app"], session.LoadedMods.Select(static m => m.ModInfo.Id));
		Assert.Equal("Hello from dep", session.Content.Localization.GetMessage("dep-greeting"));
		Assert.Equal("Hello from app", session.Content.Localization.GetMessage("app-greeting"));
		Assert.NotNull(session.ModChecksum);
		Assert.Empty(session.LoadIssues);

		var defs = session.Content.Store.All<TestZipDef>().ToDictionary(static d => d.Id, static d => d.Label);
		Assert.Equal("from-dep", defs["dep_item"]);
		Assert.Equal("from-app", defs["app_item"]);
	}

	[Fact]
	public void DuplicateManifestIdFailsFastAndReleasesAllPackageHandles()
	{
		var root = CreateTempRoot();
		try
		{
			var dataDir = Path.Combine(root, "data");
			var modDir = Path.Combine(root, "mods");
			Directory.CreateDirectory(dataDir);
			Directory.CreateDirectory(modDir);

			CreateZip(Path.Combine(modDir, "first.zip"), new Dictionary<string, byte[]>
			{
				["mod.toml"] = Utf8("""
					id = "dup"
					version = "1.0.0"
					"""),
			});
			CreateZip(Path.Combine(modDir, "second.zip"), new Dictionary<string, byte[]>
			{
				["mod.toml"] = Utf8("""
					id = "dup"
					version = "1.0.0"
					"""),
			});

			var error = Assert.Throws<ModLoadException>(() => EngineHost.Load(new EngineHostOptions
			{
				DataDirectory = dataDir,
				ModDirectory = modDir,
				PrimaryModId = null,
			}));
			Assert.Equal(ModLoadPhase.Discovery, error.Phase);
			Assert.Equal("dup", error.ModId);

			Directory.Delete(root, recursive: true);
			Assert.False(Directory.Exists(root));
		}
		finally
		{
			TryDelete(root);
		}
	}

	[Fact]
	public void BadJsonFailsInStrictModeAndReportsIssueInLenientMode()
	{
		var root = CreateTempRoot();
		try
		{
			var dataDir = Path.Combine(root, "data");
			var modDir = Path.Combine(root, "mods");
			Directory.CreateDirectory(dataDir);
			Directory.CreateDirectory(modDir);

			CreateZip(Path.Combine(modDir, "broken.zip"), new Dictionary<string, byte[]>
			{
				["mod.toml"] = Utf8("""
					id = "broken"
					version = "1.0.0"
					"""),
				["Asset/Contents/bad.json"] = Utf8("{ this is not valid json"),
			});

			var error = Assert.Throws<ModLoadException>(() => EngineHost.Load(new EngineHostOptions
			{
				DataDirectory = dataDir,
				ModDirectory = modDir,
				PrimaryModId = null,
				StrictModLoading = true,
			}));
			Assert.Equal(ModLoadPhase.Commit, error.Phase);
			Assert.Equal("broken", error.ModId);

			using (var lenient = EngineHost.Load(new EngineHostOptions
			{
				DataDirectory = dataDir,
				ModDirectory = modDir,
				PrimaryModId = null,
				StrictModLoading = false,
			}))
			{
				Assert.Single(lenient.LoadIssues);
				Assert.Equal("broken", lenient.LoadIssues[0].ModId);
			}

			Directory.Delete(root, recursive: true);
			Assert.False(Directory.Exists(root));
		}
		finally
		{
			TryDelete(root);
		}
	}

	[Fact]
	public void ThrowingModEntryPointFailsAndReleasesHandles()
	{
		var root = CreateTempRoot();
		try
		{
			var dataDir = Path.Combine(root, "data");
			var modDir = Path.Combine(root, "mods");
			Directory.CreateDirectory(dataDir);
			Directory.CreateDirectory(modDir);

			var badDll = Path.Combine(root, "BadEntry.dll");
			EmitModAssembly(badDll, "BadEntry", "BadEntry.ExplodingMod", throwInCtor: true);

			CreateZip(Path.Combine(modDir, "badentry.zip"), new Dictionary<string, byte[]>
			{
				["mod.toml"] = Utf8("""
					id = "badentry"
					version = "1.0.0"
					"""),
				["BadEntry.dll"] = File.ReadAllBytes(badDll),
			});

			var (phase, modId) = RunThrowingEntryPoint(dataDir, modDir);
			Assert.Equal(ModLoadPhase.Discovery, phase);
			Assert.Equal("badentry", modId);

			// Zip handle must be released immediately; extracted DLL mapping clears on GC after Unload().
			Directory.Delete(modDir, recursive: true);
			Assert.False(Directory.Exists(modDir));
			DeleteAfterCollect(root);
			Assert.False(Directory.Exists(root));
		}
		finally
		{
			TryDelete(root);
		}
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	private static (ModLoadPhase Phase, string? ModId) RunThrowingEntryPoint(string dataDir, string modDir)
	{
		var error = Assert.Throws<ModLoadException>(() => EngineHost.Load(new EngineHostOptions
		{
			DataDirectory = dataDir,
			ModDirectory = modDir,
			PrimaryModId = null,
			StrictModLoading = true,
		}));
		return (error.Phase, error.ModId);
	}

	[Fact]
	public void AssetMountFailureRollsBackAndReleasesAllPackageHandles()
	{
		var root = CreateTempRoot();
		try
		{
			var dataDir = Path.Combine(root, "data");
			var modDir = Path.Combine(root, "mods");
			Directory.CreateDirectory(dataDir);
			Directory.CreateDirectory(modDir);

			// Collide with an already-mounted non-reserved namespace so ModAssetMounter rejects it during Commit.
			CreateZip(Path.Combine(modDir, "colliding.zip"), new Dictionary<string, byte[]>
			{
				["mod.toml"] = Utf8("""
					id = "existing"
					version = "1.0.0"
					"""),
				["Asset/placeholder.txt"] = Utf8("collision"),
			});

			var error = Assert.Throws<ModLoadException>(() => EngineHost.Load(new EngineHostOptions
			{
				DataDirectory = dataDir,
				ModDirectory = modDir,
				AdditionalNamespaces = new Dictionary<string, Zio.IFileSystem>
				{
					["existing"] = new Zio.FileSystems.MemoryFileSystem(),
				},
				PrimaryModId = null,
			}));
			Assert.Equal(ModLoadPhase.Commit, error.Phase);

			Directory.Delete(root, recursive: true);
			Assert.False(Directory.Exists(root));
		}
		finally
		{
			TryDelete(root);
		}
	}

	[ContentTypeName("testZipDef")]
	public sealed class TestZipDef(string id) : ContentDef(id)
	{
		public string Label { get; set; } = string.Empty;
	}

	private static void EmitModAssembly(string path, string assemblyName, string typeName, bool throwInCtor)
	{
		var builder = new PersistedAssemblyBuilder(
			new AssemblyName(assemblyName),
			typeof(object).Assembly);
		var module = builder.DefineDynamicModule(assemblyName);
		var type = module.DefineType(
			typeName,
			TypeAttributes.Public | TypeAttributes.Class,
			typeof(Mod));

		var ctor = type.DefineConstructor(
			MethodAttributes.Public,
			CallingConventions.Standard,
			Type.EmptyTypes);
		var il = ctor.GetILGenerator();
		il.Emit(OpCodes.Ldarg_0);
		il.Emit(OpCodes.Call, typeof(Mod).GetConstructor(Type.EmptyTypes)!);
		if (throwInCtor)
		{
			il.Emit(OpCodes.Ldstr, "boom from ctor");
			il.Emit(OpCodes.Newobj, typeof(InvalidOperationException).GetConstructor([typeof(string)])!);
			il.Emit(OpCodes.Throw);
		}
		else
		{
			il.Emit(OpCodes.Ret);
		}

		type.CreateType();
		builder.Save(path);
	}

	private static void CreateZip(string path, IReadOnlyDictionary<string, byte[]> entries)
	{
		using var stream = File.Create(path);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
		foreach (var (name, bytes) in entries)
		{
			var entry = archive.CreateEntry(name);
			using var entryStream = entry.Open();
			entryStream.Write(bytes, 0, bytes.Length);
		}
	}

	private static byte[] Utf8(string text) => System.Text.Encoding.UTF8.GetBytes(text);

	private static string CreateTempRoot()
	{
		var path = Path.Combine(Path.GetTempPath(), "EdgeOfPlain.ModZipTests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(path);
		return path;
	}

	private static void DeleteAfterCollect(string path)
	{
		for (var i = 0; i < 15 && Directory.Exists(path); i++)
		{
			try
			{
				Directory.Delete(path, recursive: true);
				return;
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
			}
		}

		if (Directory.Exists(path))
			Directory.Delete(path, recursive: true);
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
		}
		catch
		{
			// Best effort cleanup if an assertion already failed.
		}
	}
}
