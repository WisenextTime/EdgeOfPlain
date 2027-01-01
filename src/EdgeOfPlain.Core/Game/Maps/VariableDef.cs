using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Serialization;

namespace EdgeOfPlain.Core.Game.Maps;

public sealed class VariableDef
{
	[JsonRequired]
	public string Id { get; set; } = string.Empty;

	[JsonRequired]
	public TriggerValue InitialValue { get; set; }
}

public enum TriggerVariableType
{
	Bool = 0,
	Integer = 1,
}

public readonly record struct TriggerValue
{
	private TriggerValue(TriggerVariableType type, bool boolValue, long intValue)
	{
		Type = type;
		BoolValue = boolValue;
		IntValue = intValue;
	}

	public TriggerVariableType Type { get; }
	public bool BoolValue { get; }
	public long IntValue { get; }

	public bool AsBool => Type == TriggerVariableType.Bool
		? BoolValue
		: throw new InvalidOperationException($"Trigger value is {Type}, not Bool.");

	public long AsInt => Type == TriggerVariableType.Integer
		? IntValue
		: throw new InvalidOperationException($"Trigger value is {Type}, not Integer.");

	public static TriggerValue FromBool(bool value) => new(TriggerVariableType.Bool, value, 0);

	public static TriggerValue FromInt(long value) => new(TriggerVariableType.Integer, false, value);

	public override string ToString() => Type == TriggerVariableType.Bool
		? (BoolValue ? "true" : "false")
		: IntValue.ToString(CultureInfo.InvariantCulture);
}

public sealed class TriggerValueConverter(LocalizationStore? localization = null) : JsonConverter<TriggerValue>, IJsonSchemaProvider
{
	private readonly LocalizationStore _localization = localization ?? LocalizationStore.DefaultFallback;

	public override TriggerValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		return reader.TokenType switch
		{
			JsonTokenType.True => TriggerValue.FromBool(true),
			JsonTokenType.False => TriggerValue.FromBool(false),
			JsonTokenType.Number when reader.TryGetInt64(out var intValue) => TriggerValue.FromInt(intValue),
			_ => throw new JsonException(_localization.GetMessage("error-trigger-variable-value-invalid")),
		};
	}

	public override void Write(Utf8JsonWriter writer, TriggerValue value, JsonSerializerOptions options)
	{
		if (value.Type == TriggerVariableType.Bool)
			writer.WriteBooleanValue(value.BoolValue);
		else
			writer.WriteNumberValue(value.IntValue);
	}

	public JsonObject CreateSchema(Type targetType) => new()
	{
		["type"] = new JsonArray("boolean", "integer"),
	};
}
