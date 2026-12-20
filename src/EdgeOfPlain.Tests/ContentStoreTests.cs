using System;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Serialization;
using Xunit;

namespace EdgeOfPlain.Tests;

[ContentTypeName("unit-probe")]
internal sealed class UnitProbeDef(string id) : ContentDef(id);

internal sealed class BareProbeDef(string id) : ContentDef(id);

internal abstract class AbstractProbeDef(string id) : ContentDef(id);

// ReSharper disable once UnusedTypeParameter
internal sealed class GenericProbeDef<T>(string id) : ContentDef(id);

public sealed class ContentStoreTests
{
	private readonly ContentStore _store = new(new SchemaRegistry());

	[Fact]
	public void AddAndGet_ReturnsRegisteredDefinition()
	{
		var terrain = new TerrainDef("store-ground") { SourceMod = TestMods.Base };

		_store.Add(terrain);

		Assert.Same(terrain, _store.Get("store-ground"));
		Assert.Same(terrain, _store.Get<TerrainDef>("store-ground"));
		Assert.Null(_store.Get<TilesetDef>("store-ground"));
		Assert.Equal(1, _store.Count);
	}

	[Fact]
	public void Get_UnknownIdReturnsNullAndNullIdThrows()
	{
		Assert.Null(_store.Get("nothing"));
		Assert.Throws<ArgumentNullException>(() => _store.Get(null!));
	}

	[Fact]
	public void All_FiltersByRequestedType()
	{
		_store.Add(new TerrainDef("store-a") { SourceMod = TestMods.Base });
		_store.Add(new TilesetDef("store-b") { SourceMod = TestMods.Base });
		_store.Add(new TerrainDef("store-c") { SourceMod = TestMods.Base });

		Assert.Equal(
			new[] { "store-a", "store-c" },
			_store.All<TerrainDef>().Select(def => def.Id).OrderBy(id => id, StringComparer.InvariantCulture).ToArray());
		Assert.Single(_store.All<TilesetDef>());
		Assert.Empty(_store.All<TileRendererDef>());
	}

	[Fact]
	public void Add_DuplicateId_Throws()
	{
		_store.Add(new TerrainDef("store-dup") { SourceMod = TestMods.Base });

		Assert.Throws<InvalidOperationException>(()
			=> _store.Add(new TerrainDef("store-dup") { SourceMod = TestMods.Base }));
	}

	[Fact]
	public void Remove_DeletesDefinitionAndThrowsWhenMissing()
	{
		_store.Add(new TerrainDef("store-remove") { SourceMod = TestMods.Base });

		_store.Remove(new TerrainDef("store-remove") { SourceMod = TestMods.Base });

		Assert.Null(_store.Get("store-remove"));
		Assert.False(_store.TryRemove(new TerrainDef("store-remove") { SourceMod = TestMods.Base }));
		Assert.Throws<InvalidOperationException>(()
			=> _store.Remove(new TerrainDef("store-remove") { SourceMod = TestMods.Base }));
	}

	[Fact]
	public void TryRemove_ReportsWhetherDefinitionExisted()
	{
		_store.Add(new TerrainDef("store-try") { SourceMod = TestMods.Base });

		Assert.True(_store.TryRemove(new TerrainDef("store-try") { SourceMod = TestMods.Base }));
		Assert.False(_store.TryRemove(new TerrainDef("store-try") { SourceMod = TestMods.Base }));
		Assert.Equal(0, _store.Count);
	}

	[Fact]
	public void Seal_FreezesTheStore()
	{
		_store.Add(new TerrainDef("store-sealed") { SourceMod = TestMods.Base });
		Assert.False(_store.IsSealed);

		_store.Seal();

		Assert.True(_store.IsSealed);
		Assert.Equal(1, _store.Count);
		Assert.NotNull(_store.Get("store-sealed"));
		Assert.Throws<InvalidOperationException>(()
			=> _store.Add(new TerrainDef("store-late") { SourceMod = TestMods.Base }));
		Assert.Throws<InvalidOperationException>(()
			=> _store.Remove(new TerrainDef("store-sealed") { SourceMod = TestMods.Base }));
		Assert.Throws<InvalidOperationException>(()
			=> _store.TryRemove(new TerrainDef("store-sealed") { SourceMod = TestMods.Base }));
	}
}

public sealed class ContentTypeRegistryBehaviorTests
{
	private readonly SchemaRegistry _schema = new();

	[Fact]
	public void RegisterType_AddsTypeToSnapshots()
	{
		var version = _schema.Version;

		_schema.RegisterType(typeof(UnitProbeDef));

		Assert.Contains(typeof(UnitProbeDef), (IEnumerable<Type>)_schema.Types);
		Assert.Equal(typeof(UnitProbeDef), _schema.ByName["unit-probe"]);
		Assert.Equal("unit-probe", _schema.ByType[typeof(UnitProbeDef)]);
		Assert.True(_schema.Version > version);
		Assert.Contains(
			_schema.BuildDerivedTypes<ContentDef>(),
			mapping => mapping.DerivedType == typeof(UnitProbeDef) && mapping.Discriminator == "unit-probe");
	}

	[Fact]
	public void RegisterType_RejectsInvalidTypes()
	{
		Assert.Throws<ArgumentNullException>(() => _schema.RegisterType(null!));
		Assert.Throws<ArgumentException>(() => _schema.RegisterType(typeof(string)));
		Assert.Throws<ArgumentException>(() => _schema.RegisterType(typeof(AbstractProbeDef)));
		Assert.Throws<ArgumentException>(() => _schema.RegisterType(typeof(GenericProbeDef<>)));
	}

	[Fact]
	public void TryUnRegisterType_RemovesRegistration()
	{
		_schema.RegisterType(typeof(UnitProbeDef));

		Assert.True(_schema.TryUnregisterType(typeof(UnitProbeDef)));
		Assert.False(_schema.TryUnregisterType(typeof(UnitProbeDef)));
		Assert.DoesNotContain(typeof(UnitProbeDef), (IEnumerable<Type>)_schema.Types);
		Assert.False(_schema.ByName.ContainsKey("unit-probe"));
		Assert.False(_schema.ByType.ContainsKey(typeof(UnitProbeDef)));
	}

	[Fact]
	public void UnRegisterType_ThrowsWhenUnknown()
	{
		Assert.Throws<InvalidOperationException>(() => _schema.UnregisterType(typeof(UnitProbeDef)));
	}

	[Fact]
	public void Discriminator_UsesAttributeNameOrTypeName()
	{
		Assert.Equal("unit-probe", _schema.Discriminator(typeof(UnitProbeDef)));
		Assert.Equal("BareProbeDef", _schema.Discriminator(typeof(BareProbeDef)));

		_schema.RegisterType(typeof(BareProbeDef));

		Assert.Equal("BareProbeDef", _schema.Discriminator(typeof(BareProbeDef)));
	}
}