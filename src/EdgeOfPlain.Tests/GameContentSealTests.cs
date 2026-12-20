using System;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Triggers;
using EdgeOfPlain.Core.Game.Worlds;
using Microsoft.Extensions.Logging;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class GameContentSealTests
{
	[Fact]
	public void SealPreventsMutatingSchemaTriggersComponentsCommandsSystemsAndExtensions()
	{
		var content = GameContent.CreateDefault();
		var existing = content.GetOrAddExtension(static () => new TestExtension());
		content.Seal();

		Assert.True(content.IsSealed);
		Assert.True(content.Schema.IsSealed);
		Assert.True(content.Triggers.IsSealed);
		Assert.True(content.Components.IsSealed);
		Assert.True(content.Store.IsSealed);
		Assert.True(content.Blueprints.IsSealed);
		Assert.True(content.Commands.IsSealed);
		Assert.True(content.Systems.IsSealed);
		Assert.True(content.Icons.IsSealed);

		// Reading an existing extension remains allowed.
		Assert.Same(existing, content.GetOrAddExtension(static () => new TestExtension()));
		Assert.True(content.TryGetExtension<TestExtension>(out var found));
		Assert.Same(existing, found);

		// All mutating registrations and unregistrations must fail after Seal().
		Assert.Throws<InvalidOperationException>(() => content.GetOrAddExtension(static () => new OtherExtension()));
		Assert.Throws<InvalidOperationException>(() => content.Schema.RegisterType<SealedTestDef>());
		Assert.Throws<InvalidOperationException>(() => content.Schema.RegisterConverter(new Fixed64Converter()));
		Assert.Throws<InvalidOperationException>(() => content.Schema.TryUnregisterType(typeof(PointRegionShapeDef)));
		Assert.Throws<InvalidOperationException>(() => content.Triggers.RegisterEvent(new TestEventCompiler()));
		Assert.Throws<InvalidOperationException>(() => content.Triggers.TryRegisterEvent(new TestEventCompiler()));
		Assert.Throws<InvalidOperationException>(() => content.Triggers.TryUnregisterEvent(typeof(MapStartEventDef)));
		Assert.Throws<InvalidOperationException>(() => content.Triggers.RegisterCondition(new TestConditionCompiler()));
		Assert.Throws<InvalidOperationException>(() => content.Triggers.TryUnregisterCondition(typeof(TestConditionDef)));
		Assert.Throws<InvalidOperationException>(() => content.Triggers.RegisterAction(new TestActionCompiler()));
		Assert.Throws<InvalidOperationException>(() => content.Triggers.TryUnregisterAction(typeof(TestActionDef)));
		Assert.Throws<InvalidOperationException>(() => content.Components.Register<ExtraComponent>());
		Assert.Throws<InvalidOperationException>(() => content.Commands.TryUnregisterApplier(typeof(DummyCommand)));
		Assert.Throws<InvalidOperationException>(() => content.Commands.TryUnregisterCoreApplier(typeof(DummyCommand)));
		Assert.Throws<InvalidOperationException>(() => content.Systems.TryUnregisterQueue(new DummyQueue()));
		Assert.Throws<InvalidOperationException>(() => content.Systems.TryUnregisterFrameSystem(new object()));
		Assert.Throws<InvalidOperationException>(() => content.Systems.TryUnregisterLifecycleListener(new DummyLifecycle()));
		Assert.Throws<InvalidOperationException>(() => content.Systems.TryUnregisterSnapshotParticipant(new DummyParticipant()));

		// First checksum assignment after Seal() succeeds (EngineHost computes it post-Seal); overwriting fails.
		content.ModChecksum = "abc123";
		Assert.Equal("abc123", content.ModChecksum);
		Assert.Throws<InvalidOperationException>(() => content.ModChecksum = "def456");
	}

	[Fact]
	public void DefaultFallbackLocalizationStoreIsReadOnly()
	{
		var fallback = Core.Framework.Localization.LocalizationStore.DefaultFallback;
		Assert.Throws<InvalidOperationException>(() => fallback.SetLanguage("zh-CN"));
		Assert.Throws<InvalidOperationException>(() => fallback.SetLanguage(System.Globalization.CultureInfo.GetCultureInfo("zh-CN")));
		Assert.Throws<InvalidOperationException>(() => fallback.RegisterResource("en", "k = v"));
		Assert.Throws<InvalidOperationException>(fallback.LoadAll);
	}

	[Fact]
	public void InitFileSystemScopeDisposalReleasesLogFileLock()
	{
		var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EdgeOfPlain.LogScopeTests", Guid.NewGuid().ToString("N"));
		System.IO.Directory.CreateDirectory(root);
		try
		{
			using (var files = new Core.Framework.IO.FileMountTable(root, root))
			{
				using (Core.Framework.Logging.LogUtils.InitFileSystem(files.Root))
				{
					Core.Framework.Logging.LogUtils.Logger<GameContentSealTests>()
						.LogInformation("probe log line");
				}
			}

			System.IO.Directory.Delete(root, recursive: true);
			Assert.False(System.IO.Directory.Exists(root));
		}
		finally
		{
			if (System.IO.Directory.Exists(root))
				System.IO.Directory.Delete(root, recursive: true);
		}
	}

	private sealed class TestExtension;
	private sealed class OtherExtension;
	private record struct ExtraComponent(int Value);
	private struct DummyCommand : ICommand;

	[ContentTypeName("sealedTestDef")]
	private sealed class SealedTestDef(string id) : ContentDef(id);

	[ContentTypeName("sealedTestEvent")]
	private sealed class TestEventDef : TriggerEventDef;

	[ContentTypeName("sealedTestCondition")]
	private sealed class TestConditionDef : TriggerConditionDef;

	[ContentTypeName("sealedTestAction")]
	private sealed class TestActionDef : TriggerActionDef;

	private sealed class TestEventCompiler : ITriggerEventCompiler<TestEventDef>
	{
		public ITriggerEvent? Compile(TestEventDef definition, TriggerCompileContext context) => null;
	}

	private sealed class TestConditionCompiler : ITriggerConditionCompiler<TestConditionDef>
	{
		public ITriggerCondition? Compile(TestConditionDef definition, TriggerCompileContext context) => null;
	}

	private sealed class TestActionCompiler : ITriggerActionCompiler<TestActionDef>
	{
		public ITriggerAction? Compile(TestActionDef definition, TriggerCompileContext context) => null;
	}

	private sealed class DummyQueue : IQueueSystem
	{
		public void Operation(QueueWorld gameWorld) { }
	}

	private sealed class DummyLifecycle : IEntityLifecycleListener
	{
		public void OnEntitySpawned(in Core.Game.Blueprints.EntitySpawnContext context) { }
		public void OnEntityDestroying(GameWorld world, Arch.Core.Entity entity, UnitId unitId) { }
	}

	private sealed class DummyParticipant : IWorldSnapshotParticipant
	{
		public string SectionId => "test:dummy";
		public void WriteSnapshot(WorldSnapshotWriter writer, GameWorld world) { }
		public void ReadSnapshot(WorldSnapshotReader reader, GameWorld world) { }
	}
}
