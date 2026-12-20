using System;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Triggers;
using Tomlyn.Serialization;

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

public sealed class TriggerComparisonConverter(LocalizationStore? localization = null) : TomlConverter<TriggerComparison>
{
	private readonly LocalizationStore _localization = localization ?? LocalizationStore.DefaultFallback;

	public override TriggerComparison Read(TomlReader reader)
	{
		if (reader.TokenType != TomlTokenType.String)
			throw reader.CreateException(
				BaseAssets.GetFallbackMessage(_localization.Language, "error-trigger-comparison-not-string"));

		return reader.GetString() switch
		{
			"==" => TriggerComparison.Equal,
			"!=" => TriggerComparison.NotEqual,
			">" => TriggerComparison.Greater,
			">=" => TriggerComparison.GreaterOrEqual,
			"<" => TriggerComparison.Less,
			"<=" => TriggerComparison.LessOrEqual,
			var value => throw reader.CreateException(
				BaseAssets.GetFallbackMessage(
					_localization.Language,
					"error-trigger-comparison-unknown",
					("value", value))),
		};
	}

	public override void Write(TomlWriter writer, TriggerComparison value)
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
}

[ContentTypeName("variableCompare")]
public sealed class VariableCompareConditionDef : TriggerConditionDef
{
	[TomlRequired]
	[MapReference(MapReferenceKind.Variable)]
	public string Variable { get; set; } = string.Empty;

	public TriggerComparison Operator { get; set; } = TriggerComparison.Equal;

	[TomlRequired]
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
