using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Serialization;

namespace EdgeOfPlain.Core.Game.Maps;

public sealed class TriggerDef
{
	[JsonRequired]
	public string Id { get; set; } = string.Empty;

	public bool Enabled { get; set; } = true;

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

[PolymorphicType]
public abstract class TriggerEventDef;

[ContentTypeName("mapStart")]
public sealed class MapStartEventDef : TriggerEventDef;

[ContentTypeName("never")]
public sealed class NeverEventDef : TriggerEventDef;

[ContentTypeName("everyTick")]
public sealed class EveryTickEventDef : TriggerEventDef
{
	[JsonRequired]
	public int Tick { get; set; }
}

[ContentTypeName("enter")]
public sealed class EnterEventDef : TriggerEventDef
{
	[JsonRequired]
	[MapReference(MapReferenceKind.Region)]
	public string Region { get; set; } = string.Empty;
}

[ContentTypeName("exit")]
public sealed class ExitEventDef : TriggerEventDef
{
	[JsonRequired]
	[MapReference(MapReferenceKind.Region)]
	public string Region { get; set; } = string.Empty;
}

[PolymorphicType]
public abstract class TriggerConditionDef;

[PolymorphicType]
public abstract class TriggerActionDef;

public sealed class TriggerModeConverter(LocalizationStore? localization = null) : JsonConverter<TriggerMode>, IJsonSchemaProvider
{
	private readonly LocalizationStore _localization = localization ?? LocalizationStore.DefaultFallback;

	public override TriggerMode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.String)
			throw new JsonException(_localization.GetMessage("error-trigger-mode-not-string"));

		return reader.GetString() switch
		{
			"repeatable" => TriggerMode.Repeatable,
			"once" => TriggerMode.Once,
			var value => throw new JsonException(
				_localization.GetMessage("error-trigger-mode-unknown", ("value", value ?? string.Empty))),
		};
	}

	public override void Write(Utf8JsonWriter writer, TriggerMode value, JsonSerializerOptions options)
	{
		writer.WriteStringValue(value switch
		{
			TriggerMode.Repeatable => "repeatable",
			TriggerMode.Once => "once",
			_ => throw new InvalidOperationException($"Unknown trigger mode '{value}'."),
		});
	}

	public JsonObject CreateSchema(Type targetType) => new()
	{
		["type"] = "string",
		["enum"] = new JsonArray("repeatable", "once"),
	};
}
