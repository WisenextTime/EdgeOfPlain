using System;
using System.Globalization;
using EdgeOfPlain.Core.Framework.Localization;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Game.Maps;

public sealed class VariableDef
{
	[TomlRequired]
	public string Id { get; set; } = string.Empty;

	[TomlRequired]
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

public sealed class TriggerValueConverter(LocalizationStore? localization = null) : TomlConverter<TriggerValue>
{
	private readonly LocalizationStore _localization = localization ?? LocalizationStore.DefaultFallback;

	public override TriggerValue Read(TomlReader reader)
	{
		return reader.TokenType switch
		{
			TomlTokenType.Boolean => TriggerValue.FromBool(reader.GetBoolean()),
			TomlTokenType.Integer => TriggerValue.FromInt(reader.GetInt64()),
			_ => throw reader.CreateException(_localization.GetMessage("error-trigger-variable-value-invalid")),
		};
	}

	public override void Write(TomlWriter writer, TriggerValue value)
	{
		if (value.Type == TriggerVariableType.Bool)
			writer.WriteBooleanValue(value.BoolValue);
		else
			writer.WriteIntegerValue(value.IntValue);
	}
}
