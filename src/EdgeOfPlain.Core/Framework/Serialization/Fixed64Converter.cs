using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Framework.Serialization;

public sealed class Fixed64Converter : JsonConverter<Fixed64>, IJsonSchemaProvider
{
	public override Fixed64 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.Number)
			throw new JsonException($"Expected a JSON number for Fixed64, got {reader.TokenType}.");

		return Fixed64.FromDecimal(reader.GetDecimal());
	}

	public override void Write(Utf8JsonWriter writer, Fixed64 value, JsonSerializerOptions options)
	{
		var integer = (long)value;
		if ((Fixed64)integer == value)
			writer.WriteNumberValue(integer);
		else
			writer.WriteNumberValue((decimal)value);
	}

	public JsonObject CreateSchema(Type targetType) => new()
	{
		["type"] = "number",
	};
}
