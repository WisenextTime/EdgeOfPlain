using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Triggers;

namespace EdgeOfPlain.Content.Base.Triggers.Conditions;

public enum TriggerComparison
{
	Equal,
	NotEqual,
	Greater,
	GreaterOrEqual,
	Less,
	LessOrEqual,
}

public sealed class TriggerComparisonConverter(LocalizationStore? localization = null) : JsonConverter<TriggerComparison>, IJsonSchemaProvider
{
	private readonly LocalizationStore _localization = localization ?? LocalizationStore.DefaultFallback;

	public override TriggerComparison Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.String)
			throw new JsonException(
				BaseAssets.GetFallbackMessage(_localization.Language, "error-trigger-comparison-not-string"));

		return reader.GetString() switch
		{
			"==" => TriggerComparison.Equal,
			"!=" => TriggerComparison.NotEqual,
			">" => TriggerComparison.Greater,
			">=" => TriggerComparison.GreaterOrEqual,
			"<" => TriggerComparison.Less,
			"<=" => TriggerComparison.LessOrEqual,
			var value => throw new JsonException(
				BaseAssets.GetFallbackMessage(
					_localization.Language,
					"error-trigger-comparison-unknown",
					("value", value ?? string.Empty))),
		};
	}

	public override void Write(Utf8JsonWriter writer, TriggerComparison value, JsonSerializerOptions options)
	{
		writer.WriteStringValue(value switch
		{
			TriggerComparison.Equal => "==",
			TriggerComparison.NotEqual => "!=",
			TriggerComparison.Greater => ">",
			TriggerComparison.GreaterOrEqual => ">=",
			TriggerComparison.Less => "<",
			TriggerComparison.LessOrEqual => "<=",
			_ => throw new InvalidOperationException($"Unknown trigger comparison operator '{value}'."),
		});
	}

	public JsonObject CreateSchema(Type targetType) => new()
	{
		["type"] = "string",
		["enum"] = new JsonArray("==", "!=", ">", ">=", "<", "<="),
	};
}

[ContentTypeName("variableCompare")]
public sealed class VariableCompareConditionDef : TriggerConditionDef
{
	[JsonRequired]
	[MapReference(MapReferenceKind.Variable)]
	public string Variable { get; set; } = string.Empty;

	public TriggerComparison Operator { get; set; } = TriggerComparison.Equal;

	[JsonRequired]
	public TriggerValue Value { get; set; }
}

internal sealed class VariableCompareConditionCompiler : ITriggerConditionCompiler<VariableCompareConditionDef>
{
	public ITriggerCondition? Compile(VariableCompareConditionDef definition, TriggerCompileContext context)
	{
		if (string.IsNullOrWhiteSpace(definition.Variable))
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-variable-compare-missing-variable",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetVariable(definition.Variable, out var variable))
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-variable-compare-undefined-variable",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
			return null;
		}

		if (!IsComparison(definition.Operator))
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-variable-compare-invalid-operator",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (variable.Type != definition.Value.Type)
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-variable-compare-value-type-mismatch",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
			return null;
		}

		if (variable.Type == TriggerVariableType.Bool &&
		    definition.Operator is not (TriggerComparison.Equal or TriggerComparison.NotEqual))
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-variable-compare-bool-operator",
				("trigger", context.TriggerLabel), ("variable", definition.Variable)));
			return null;
		}

		return new VariableCompareCondition(variable.Index, definition.Operator, definition.Value);
	}

	private static bool IsComparison(TriggerComparison comparison)
		=> comparison is TriggerComparison.Equal or TriggerComparison.NotEqual or
			TriggerComparison.Greater or TriggerComparison.GreaterOrEqual or
			TriggerComparison.Less or TriggerComparison.LessOrEqual;
}

internal sealed class VariableCompareCondition(
	int variableIndex,
	TriggerComparison comparison,
	TriggerValue expected) : ITriggerCondition
{
	public bool Evaluate(in TriggerContext context)
	{
		var current = context.Runtime.GetVariable(variableIndex);

		if (expected.Type == TriggerVariableType.Bool)
		{
			var equal = current.Type == TriggerVariableType.Bool && current.BoolValue == expected.BoolValue;
			return comparison == TriggerComparison.Equal ? equal : !equal;
		}

		var left = current.AsInt;
		var right = expected.IntValue;
		return comparison switch
		{
			TriggerComparison.Equal => left == right,
			TriggerComparison.NotEqual => left != right,
			TriggerComparison.Greater => left > right,
			TriggerComparison.GreaterOrEqual => left >= right,
			TriggerComparison.Less => left < right,
			TriggerComparison.LessOrEqual => left <= right,
			_ => false,
		};
	}
}
