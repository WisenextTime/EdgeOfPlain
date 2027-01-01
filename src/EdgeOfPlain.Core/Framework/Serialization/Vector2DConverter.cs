using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Framework.Serialization;

public sealed class Vector2DConverter : JsonConverter<Vector2d>, IJsonSchemaProvider
{
	private static readonly Fixed64Converter _componentConverter = new();

	public override Vector2d Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.StartArray)
			throw new JsonException("Expected a JSON array [x, y] for Vector2d.");

		if (!reader.Read())
			throw new JsonException("Unexpected end of JSON while reading Vector2d.");
		var x = ReadComponent(ref reader, options);

		if (!reader.Read())
			throw new JsonException("Unexpected end of JSON while reading Vector2d.");
		var y = ReadComponent(ref reader, options);

		if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
			throw new JsonException("Expected exactly two numbers [x, y] for Vector2d.");

		// Leave reader positioned ON EndArray per System.Text.Json contract.
		return new Vector2d(x, y);
	}

	public override void Write(Utf8JsonWriter writer, Vector2d value, JsonSerializerOptions options)
	{
		writer.WriteStartArray();
		_componentConverter.Write(writer, value.X, options);
		_componentConverter.Write(writer, value.Y, options);
		writer.WriteEndArray();
	}

	public JsonObject CreateSchema(Type targetType) => new()
	{
		["type"] = "array",
		["prefixItems"] = new JsonArray(
			new JsonObject { ["type"] = "number" },
			new JsonObject { ["type"] = "number" }),
		["minItems"] = 2,
		["maxItems"] = 2,
	};

	private static Fixed64 ReadComponent(ref Utf8JsonReader reader, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.Number)
			throw new JsonException("Vector2d components must be numbers.");

		return _componentConverter.Read(ref reader, typeof(Fixed64), options);
	}
}
