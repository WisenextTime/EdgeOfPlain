using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Utils.Toml;
using FixedMathSharp;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Game.Worlds.Maps;

public sealed class TriggerDef
{
	[TomlRequired]
	public string Id { get; set; } = string.Empty;

	public bool Enabled { get; set; } = true;

	[TomlConverter(typeof(TriggerModeConverter))]
	public TriggerMode Mode { get; set; } = TriggerMode.Repeatable;

	public List<TriggerEventDef> Events { get; set; } = [];
	public List<TriggerConditionDef> Conditions { get; set; } = [];
	public List<TriggerActionDef> Actions { get; set; } = [];
}

public enum TriggerMode
{
	Repeatable,
	Once,
}

[TomlPolymorphic]
public abstract class TriggerEventDef;

[ContentTypeName("mapStart")]
public sealed class MapStartEventDef : TriggerEventDef;

[ContentTypeName("never")]
public sealed class NeverEventDef : TriggerEventDef;

[TomlPolymorphic]
public abstract class TriggerConditionDef;

[ContentTypeName("variableCompare")]
public sealed class VariableCompareConditionDef : TriggerConditionDef
{
	[TomlRequired]
	public string Variable { get; set; } = string.Empty;

	[TomlConverter(typeof(TriggerComparisonConverter))]
	public TriggerComparison Operator { get; set; } = TriggerComparison.Equal;

	[TomlRequired]
	[TomlConverter(typeof(TriggerValueConverter))]
	public TriggerValue Value { get; set; }
}

[TomlPolymorphic]
public abstract class TriggerActionDef;

[ContentTypeName("spawnUnit")]
public sealed class SpawnUnitActionDef : TriggerActionDef
{
	[TomlRequired]
	public string Entity { get; set; } = string.Empty;

	[TomlRequired]
	public string At { get; set; } = string.Empty;

	[TomlRequired]
	public int Owner { get; set; }

	[TomlConverter(typeof(Fixed64Converter))]
	public Fixed64 Rotation { get; set; }
}

[ContentTypeName("setVariable")]
public sealed class SetVariableActionDef : TriggerActionDef
{
	[TomlRequired]
	public string Variable { get; set; } = string.Empty;

	[TomlRequired]
	[TomlConverter(typeof(TriggerValueConverter))]
	public TriggerValue Value { get; set; }
}

[ContentTypeName("callTrigger")]
public sealed class CallTriggerActionDef : TriggerActionDef
{
	[TomlRequired]
	public string Trigger { get; set; } = string.Empty;
}

public enum TriggerComparison
{
	Equal,
	NotEqual,
	Greater,
	GreaterOrEqual,
	Less,
	LessOrEqual,
}

public sealed class TriggerModeConverter : TomlConverter<TriggerMode>
{
	public override TriggerMode Read(TomlReader reader)
	{
		if (reader.TokenType != TomlTokenType.String)
			throw reader.CreateException("Trigger mode must be a string ('repeatable' or 'once').");

		return reader.GetString() switch
		{
			"repeatable" => TriggerMode.Repeatable,
			"once" => TriggerMode.Once,
			var value => throw reader.CreateException(
				$"Unknown trigger mode '{value}'. Expected 'repeatable' or 'once'."),
		};
	}

	public override void Write(TomlWriter writer, TriggerMode value)
	{
		writer.WriteStringValue(value switch
		{
			TriggerMode.Repeatable => "repeatable",
			TriggerMode.Once => "once",
			_ => throw new InvalidOperationException($"Unknown trigger mode '{value}'."),
		});
	}
}

public sealed class TriggerComparisonConverter : TomlConverter<TriggerComparison>
{
	public override TriggerComparison Read(TomlReader reader)
	{
		if (reader.TokenType != TomlTokenType.String)
			throw reader.CreateException("Trigger comparison operator must be a string.");

		return reader.GetString() switch
		{
			"==" => TriggerComparison.Equal,
			"!=" => TriggerComparison.NotEqual,
			">" => TriggerComparison.Greater,
			">=" => TriggerComparison.GreaterOrEqual,
			"<" => TriggerComparison.Less,
			"<=" => TriggerComparison.LessOrEqual,
			var value => throw reader.CreateException(
				$"Unknown trigger comparison operator '{value}'. Expected '==', '!=', '>', '>=', '<' or '<='."),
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
