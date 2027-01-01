using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Mods;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class JsonSchemaTests
{
	private static GameContent CreateFullContent()
	{
		var content = GameContent.CreateDefault();
		var mod = new BaseMod();
		foreach (var type in mod.RegisterTypes!)
			content.Schema.RegisterType(type);
		using var ctx = new ModContext(mod, content);
		BaseMod.RegisterTriggerSchema(ctx);
		content.Schema.Refresh();
		return content;
	}

	private static string FindRepoRoot()
	{
		var dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null)
		{
			if (File.Exists(Path.Combine(dir.FullName, "EdgeOfPlain.slnx")))
				return dir.FullName;
			dir = dir.Parent;
		}

		throw new DirectoryNotFoundException("Could not locate repository root.");
	}

	[Fact]
	public void ContentAndMapSchemasContainExpectedDiscriminatorsAndCustomTypes()
	{
		var content = CreateFullContent();
		var contentSchema = content.Schema.ExportJsonSchema<ContentDef>("Edge of Plain Content Definition");
		var mapSchema = content.Schema.ExportJsonSchema<Map>("Edge of Plain Map");

		Assert.Equal(JsonSchemaBuilder.Draft202012, contentSchema["$schema"]?.GetValue<string>());
		Assert.Equal(JsonSchemaBuilder.Draft202012, mapSchema["$schema"]?.GetValue<string>());

		var contentJson = contentSchema.ToJsonString(content.Schema.Options);
		string[] contentDiscriminators =
		[
			"entity", "tileset", "terrain", "tileRenderer", "faction", "resource",
			"movementTrait", "turretsTrait", "animationTrait", "buildingTrait", "visionTrait",
			"flight", "instant", "arc", "verticalMissile", "pierce", "areaDamage", "split",
		];
		foreach (var d in contentDiscriminators)
			Assert.Contains($"\"const\":\"{d}\"", contentJson);

		var mapJson = mapSchema.ToJsonString(content.Schema.Options);
		string[] mapDiscriminators =
		[
			"point", "rect", "circle",
			"mapStart", "never", "everyTick", "enter", "exit",
			"variableCompare", "spawnUnit", "playerSpawnPoint", "setVariable", "callTrigger",
		];
		foreach (var d in mapDiscriminators)
			Assert.Contains($"\"const\":\"{d}\"", mapJson);

		// Custom converter schemas should not collapse to empty objects.
		Assert.Contains("\"contentEncoding\":\"base64\"", mapJson);
		Assert.Contains("\"repeatable\"", mapJson);
		Assert.Contains("\"once\"", mapJson);
		Assert.Contains("\"==\"", mapJson);
		Assert.Contains("\"<=\"", mapJson);
		Assert.Contains("\"prefixItems\"", mapJson);
	}

	[Fact]
	public void JsoncCommentsTrailingCommasAndOutOfOrderSchemaPropertyAreAccepted()
	{
		var content = CreateFullContent();
		const string jsonc = """
			{
				// Leading comment and "$schema" BEFORE "type"
				"$schema": "../../schemas/content.schema.json",
				"id": "commentedUnit",
				"type": "entity",
				/* block comment */
				"maxHealth": 120,
				"texture": "Textures/Units/Test/test#circle",
				"traits": [
					{
						"type": "movementTrait",
						"maxVelocity": 42.5,
						"rotationalVelocity": 3.25,
					},
				],
			}
			""";

		var def = ContentSerializer.Deserialize<ContentDef>(jsonc, content.Schema);
		var entity = Assert.IsType<EntityDef>(def);
		Assert.Equal("commentedUnit", entity.Id);
		Assert.Equal(120, entity.MaxHealth);
		var movement = Assert.IsType<MovementTrait>(Assert.Single(entity.Traits));
		Assert.Equal((Fixed64)42.5, movement.MaxVelocity);
		Assert.Equal((Fixed64)3.25, movement.RotationalVelocity);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(-42)]
	[InlineData(2.5)]
	[InlineData(-0.125)]
	[InlineData(123.456787109375)]
	public void Fixed64RoundTripsThroughJsonDeterministically(double raw)
	{
		var original = (Fixed64)raw;
		var json = JsonSerializer.Serialize(original, SchemaRegistry.DefaultOptions);
		var restored = JsonSerializer.Deserialize<Fixed64>(json, SchemaRegistry.DefaultOptions);
		Assert.Equal(original, restored);
		Assert.Equal(original.m_rawValue, restored.m_rawValue);
	}

	[Fact]
	public void CommittedSchemaFilesMatchGeneratorOutput()
	{
		var content = CreateFullContent();
		var root = FindRepoRoot();

		var contentPath = Path.Combine(root, "schemas", "content.schema.json");
		var mapPath = Path.Combine(root, "schemas", "map.schema.json");

		var expectedContent = content.Schema.ExportJsonSchema<ContentDef>("Edge of Plain Content Definition")
			.ToJsonString(content.Schema.IndentedOptions);
		var expectedMap = content.Schema.ExportJsonSchema<Map>("Edge of Plain Map")
			.ToJsonString(content.Schema.IndentedOptions);

		if (string.Equals(Environment.GetEnvironmentVariable("EOP_UPDATE_SCHEMAS"), "1", StringComparison.Ordinal))
		{
			Directory.CreateDirectory(Path.Combine(root, "schemas"));
			File.WriteAllText(contentPath, expectedContent + Environment.NewLine);
			File.WriteAllText(mapPath, expectedMap + Environment.NewLine);
		}

		Assert.True(File.Exists(contentPath), "Missing schemas/content.schema.json. Run with EOP_UPDATE_SCHEMAS=1 to regenerate.");
		Assert.True(File.Exists(mapPath), "Missing schemas/map.schema.json. Run with EOP_UPDATE_SCHEMAS=1 to regenerate.");

		var actualContent = JsonNode.Parse(File.ReadAllText(contentPath))!;
		var actualMap = JsonNode.Parse(File.ReadAllText(mapPath))!;

		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expectedContent), actualContent),
			"schemas/content.schema.json is out of date. Run with EOP_UPDATE_SCHEMAS=1 to regenerate.");
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expectedMap), actualMap),
			"schemas/map.schema.json is out of date. Run with EOP_UPDATE_SCHEMAS=1 to regenerate.");
	}
}
