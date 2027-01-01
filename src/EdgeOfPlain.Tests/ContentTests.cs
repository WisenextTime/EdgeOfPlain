using System;
using System.Collections.Generic;
using System.Reflection;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Mods;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[ContentTypeName("probe")]
public sealed class ProbeDef(string id) : ContentDef(id)
{
	public int Value { get; set; }
}

[ContentTypeName("late")]
public sealed class LateProbeDef(string id) : ContentDef(id)
{
	public int Value { get; set; }
}

[ContentTypeName("dup")]
public sealed class DuplicateProbeDef(string id) : ContentDef(id);

[ContentTypeName("shared")]
public sealed class SharedNameProbeDef(string id) : ContentDef(id);

[ContentTypeName("shared")]
public sealed class SharedNameProbeDef2(string id) : ContentDef(id);

[ContentTypeName("snapshot")]
public sealed class SnapshotProbeDef(string id) : ContentDef(id);

internal static class RegistryProbes
{
	public static void Ensure(SchemaRegistry schema, Type type)
	{
		if (!schema.ByType.ContainsKey(type)) schema.RegisterType(type);
	}
}

public sealed class TerrainTests
{
	[Fact]
	public void Allows_MatchesAnyRequestedFlag()
	{
		var ground = new TerrainDef("ground") { Passage = PassageMask.Ground };

		Assert.True(ground.Allows(PassageMask.Ground));
		Assert.True(ground.Allows(PassageMask.Air | PassageMask.Ground));
		Assert.False(ground.Allows(PassageMask.Air));
		Assert.False(ground.Allows(PassageMask.Water | PassageMask.Cliff));
	}

	[Fact]
	public void Allows_IsFalseForEmptyRequirement()
	{
		var airAndGround = new TerrainDef("x")
		{
			Passage = PassageMask.Air | PassageMask.Ground,
		};

		Assert.True(airAndGround.Allows(PassageMask.Air));
		Assert.True(airAndGround.Allows(PassageMask.Air | PassageMask.Water));
		Assert.False(airAndGround.Allows(PassageMask.None));
		Assert.False(new TerrainDef("bare").Allows(PassageMask.Air));
	}

	[Fact]
	public void DefaultsAreMoveCostOneAndNoPassage()
	{
		var terrain = new TerrainDef("bare");

		Assert.Equal(1, terrain.MoveCost);
		Assert.Equal(PassageMask.None, terrain.Passage);
	}
}

public sealed class ContentTypeRegistryTests
{
	private readonly SchemaRegistry _schema = new();

	[Fact]
	public void RegisterType_RejectsDuplicateType()
	{
		var type = typeof(DuplicateProbeDef);
		RegistryProbes.Ensure(_schema, type);

		Assert.Throws<InvalidOperationException>(() => _schema.RegisterType(type));
	}

	[Fact]
	public void RegisterType_RejectsDuplicateDiscriminator()
	{
		RegistryProbes.Ensure(_schema, typeof(SharedNameProbeDef));

		Assert.Throws<InvalidOperationException>(() => _schema.RegisterType(typeof(SharedNameProbeDef2)));
	}

	[Fact]
	public void RegisteredTypesAreVisibleInSnapshots()
	{
		RegistryProbes.Ensure(_schema, typeof(SnapshotProbeDef));

		Assert.Contains(typeof(SnapshotProbeDef), (IEnumerable<Type>)_schema.Types);
		Assert.Equal(typeof(SnapshotProbeDef), _schema.ByName["snapshot"]);
		Assert.Equal("snapshot", _schema.ByType[typeof(SnapshotProbeDef)]);
		Assert.NotEmpty(_schema.BuildDerivedTypes<ContentDef>());
	}

	[Fact]
	public void ContentTypeNameAttributeOverridesTypeName()
	{
		Assert.Equal("probe", typeof(ProbeDef).GetCustomAttribute<ContentTypeNameAttribute>()!.Name);
		Assert.Null(typeof(NoAttributeProbeDef).GetCustomAttribute<ContentTypeNameAttribute>());
	}
}

public sealed class NoAttributeProbeDef(string id) : ContentDef(id);

public sealed class ContentDefPathTests
{
	[Fact]
	public void ResolveResourcePathPrefixesPathsWithTheSourceMod()
	{
		var def = new ProbeDef("probe") { SourceMod = new ModInfo("test", new Version(1, 0, 0)) };

		Assert.Equal("/assets/test/path/to/resource.res", def.ResolveResourcePath("path/to/resource.res"));
		Assert.Equal("/assets/test/path/to/resource.res", def.ResolveResourcePath("/path/to/resource.res"));
		Assert.Equal("/assets/test/path/to/resource.res", def.ResolveResourcePath(@"path\to\resource.res"));
	}

	[Fact]
	public void ResolveResourcePathKeepsAbsoluteAssetPaths()
	{
		var def = new ProbeDef("probe") { SourceMod = new ModInfo("test", new Version(1, 0, 0)) };

		Assert.Equal("/assets/other/path.res", def.ResolveResourcePath("/assets/other/path.res"));
	}

	[Fact]
	public void ResolveResourcePathRejectsForeignSchemes()
	{
		var def = new ProbeDef("probe") { SourceMod = new ModInfo("test", new Version(1, 0, 0)) };

		Assert.Throws<ArgumentException>(() => def.ResolveResourcePath("data://logs/latest.log"));
		Assert.Throws<ArgumentException>(() => def.ResolveResourcePath("assets://test/path.res"));
	}

	[Fact]
	public void ResolveResourcePathRejectsEmptyPaths()
	{
		var def = new ProbeDef("probe") { SourceMod = new ModInfo("test", new Version(1, 0, 0)) };

		Assert.Throws<ArgumentException>(() => def.ResolveResourcePath(""));
		Assert.Throws<ArgumentException>(() => def.ResolveResourcePath("   "));
	}
}

public sealed class ContentSerializerTests
{
	private readonly SchemaRegistry _schema = new SchemaRegistry().RegisterDefaultConverters();

	[Fact]
	public void TerrainRoundTripsThroughJson()
	{
		RegistryProbes.Ensure(_schema, typeof(TerrainDef));
		_schema.Refresh();

		var original = new TerrainDef("mud")
		{
			Passage = PassageMask.Ground,
			MoveCost = 3,
		};

		var json = ContentSerializer.Serialize(original, _schema);
		var restored = ContentSerializer.Deserialize<ContentDef>(json, _schema);

		var terrain = Assert.IsType<TerrainDef>(restored);
		Assert.Equal("mud", terrain.Id);
		Assert.Equal(3, terrain.MoveCost);
		Assert.Equal(PassageMask.Ground, terrain.Passage);
	}

	[Fact]
	public void TilesetJsonCanBeDeserialized()
	{
		RegistryProbes.Ensure(_schema, typeof(TilesetDef));
		_schema.Refresh();

		var json = """
		           {
		           	"type": "tileset",
		           	"id": "tiles",
		           	"texture": "/assets/test/Tiles#main",
		           	"width": 8,
		           	"height": 4,
		           	"tileWidth": 16
		           }
		           """;

		var restored = ContentSerializer.Deserialize<ContentDef>(json, _schema);

		var tileset = Assert.IsType<TilesetDef>(restored);
		Assert.Equal(8, tileset.Width);
		Assert.Equal(4, tileset.Height);
		Assert.Equal(16, tileset.TileWidth);
	}

	[Fact]
	public void SerializerPicksUpTypesRegisteredLater()
	{
		_schema.Refresh();
		RegistryProbes.Ensure(_schema, typeof(LateProbeDef));

		var restored = ContentSerializer.Deserialize<ContentDef>("""{ "type": "late", "id": "x", "value": 7 }""", _schema);

		Assert.Equal(7, Assert.IsType<LateProbeDef>(restored).Value);
	}

	[Fact]
	public void EntityDefRoundTripsThroughJsonWithTraits()
	{
		RegistryProbes.Ensure(_schema, typeof(EntityDef));
		RegistryProbes.Ensure(_schema, typeof(MovementTrait));
		_schema.Refresh();

		var json = """
		           {
		           	"type": "entity",
		           	"id": "tower",
		           	"maxHealth": 200,
		           	"initHealth": 1.0,
		           	"texture": "Textures/Buildings/tower#tower",
		           	"traits": [
		           		{
		           			"type": "movementTrait",
		           			"maxVelocity": 50.0,
		           			"acceleration": 70.0,
		           			"rotationalVelocity": 5.0
		           		}
		           	]
		           }
		           """;

		var restored = ContentSerializer.Deserialize<ContentDef>(json, _schema);

		var entity = Assert.IsType<EntityDef>(restored);
		Assert.Equal("tower", entity.Id);
		Assert.Equal(200, entity.MaxHealth);
		Assert.Equal((Fixed64)1, entity.InitHealth);
		Assert.Equal("Textures/Buildings/tower#tower", entity.Texture);
		var movement = Assert.IsType<MovementTrait>(Assert.Single(entity.Traits));
		Assert.Equal((Fixed64)50, movement.MaxVelocity);
	}

	[Fact]
	public void ResourceDefRoundTripsStorageLimitThroughJson()
	{
		RegistryProbes.Ensure(_schema, typeof(ResourceDef));
		_schema.Refresh();

		var json = """
		           {
		           	"type": "resource",
		           	"id": "ore",
		           	"storageLimit": 5.5
		           }
		           """;

		var restored = ContentSerializer.Deserialize<ContentDef>(json, _schema);

		var resource = Assert.IsType<ResourceDef>(restored);
		Assert.Equal("ore", resource.Id);
		Assert.Equal((Fixed64)5.5, resource.StorageLimit);

		var unlimited = Assert.IsType<ResourceDef>(ContentSerializer.Deserialize<ContentDef>("""
			{
				"type": "resource",
				"id": "wood",
				"storageLimit": -1
			}
			""", _schema));
		Assert.Equal(ResourceDef.UnlimitedStorageLimit, unlimited.StorageLimit);

		var omitted = Assert.IsType<ResourceDef>(ContentSerializer.Deserialize<ContentDef>("""
			{
				"type": "resource",
				"id": "stone"
			}
			""", _schema));
		Assert.Equal(ResourceDef.UnlimitedStorageLimit, omitted.StorageLimit);
	}

	[Fact]
	public void ContentDefToStringContainsTypeAndId()
	{
		RegistryProbes.Ensure(_schema, typeof(DuplicateProbeDef));

		var text = new DuplicateProbeDef("mud") { SourceMod = new ModInfo("test", new Version(1, 0, 0)) }.ToString();

		Assert.Contains("dup", text);
		Assert.Contains("mud", text);
	}
}
