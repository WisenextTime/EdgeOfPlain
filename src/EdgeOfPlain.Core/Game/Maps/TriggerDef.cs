using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Game.Maps;

public sealed class TriggerDef
{
	[TomlRequired]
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

[TomlPolymorphic]
public abstract class TriggerEventDef;

[ContentTypeName("mapStart")]
public sealed class MapStartEventDef : TriggerEventDef;

[ContentTypeName("never")]
public sealed class NeverEventDef : TriggerEventDef;

[ContentTypeName("everyTick")]
public sealed class EveryTickEventDef : TriggerEventDef
{
	[TomlRequired]
	public int Tick { get; set; }
}

[ContentTypeName("enter")]
public sealed class EnterEventDef : TriggerEventDef
{
	[TomlRequired]
	[MapReference(MapReferenceKind.Region)]
	public string Region { get; set; } = string.Empty;
}

[ContentTypeName("exit")]
public sealed class ExitEventDef : TriggerEventDef
{
	[TomlRequired]
	[MapReference(MapReferenceKind.Region)]
	public string Region { get; set; } = string.Empty;
}

[TomlPolymorphic]
public abstract class TriggerConditionDef;

[TomlPolymorphic]
public abstract class TriggerActionDef;

public sealed class TriggerModeConverter(LocalizationStore? localization = null) : TomlConverter<TriggerMode>
{
	private readonly LocalizationStore _localization = localization ?? LocalizationStore.DefaultFallback;

	public override TriggerMode Read(TomlReader reader)
	{
		if (reader.TokenType != TomlTokenType.String)
			throw reader.CreateException(_localization.GetMessage("error-trigger-mode-not-string"));

		return reader.GetString() switch
		{
			"repeatable" => TriggerMode.Repeatable,
			"once" => TriggerMode.Once,
			var value => throw reader.CreateException(
				_localization.GetMessage("error-trigger-mode-unknown", ("value", value))),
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
