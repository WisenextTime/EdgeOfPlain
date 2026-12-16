using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.Core.Game.Worlds.Triggers;

namespace EdgeOfPlain.MapEditor.Services;

public sealed record TriggerTypeOption(Type Type, string Discriminator, string Label);

/// <summary>
/// Lists the trigger event, condition, action and region-shape types the core schema accepts. The lists
/// come from <see cref="MapSchemaRegistry"/> rather than from the built-in definitions, so a type
/// registered by a mod shows up in the editor's add menus without an editor change.
/// </summary>
public static class TriggerTypeCatalog
{
	public static IReadOnlyList<TriggerTypeOption> GetEvents()
		=> Build<TriggerEventDef>("Trigger.Event.");

	public static IReadOnlyList<TriggerTypeOption> GetConditions()
		=> Build<TriggerConditionDef>("Trigger.Condition.");

	public static IReadOnlyList<TriggerTypeOption> GetActions()
		=> Build<TriggerActionDef>("Trigger.Action.");

	public static IReadOnlyList<TriggerTypeOption> GetRegionShapes()
		=> Build<RegionShapeDef>("Trigger.Shape.");

	public static string EventLabel(Type type) => LabelFor<TriggerEventDef>(type, "Trigger.Event.");

	public static string ConditionLabel(Type type) => LabelFor<TriggerConditionDef>(type, "Trigger.Condition.");

	public static string ActionLabel(Type type) => LabelFor<TriggerActionDef>(type, "Trigger.Action.");

	public static string ShapeLabel(Type type) => LabelFor<RegionShapeDef>(type, "Trigger.Shape.");

	private static IReadOnlyList<TriggerTypeOption> Build<TBase>(string keyPrefix)
	{
		var options = new List<TriggerTypeOption>();
		foreach (var entry in MapSchemaRegistry.BuildDerivedTypes<TBase>())
		{
			var discriminator = entry.Discriminator?.ToString() ?? string.Empty;
			options.Add(new TriggerTypeOption(entry.DerivedType, discriminator, Label(keyPrefix, discriminator, entry.DerivedType)));
		}

		return options;
	}

	private static string LabelFor<TBase>(Type type, string keyPrefix)
	{
		foreach (var entry in MapSchemaRegistry.BuildDerivedTypes<TBase>())
		{
			if (entry.DerivedType == type)
				return Label(keyPrefix, entry.Discriminator?.ToString() ?? string.Empty, type);
		}

		return type.Name;
	}

	private static string Label(string keyPrefix, string discriminator, Type type)
	{
		var name = string.IsNullOrEmpty(discriminator)
			? type.Name
			: char.ToUpperInvariant(discriminator[0]) + discriminator[1..];
		var key = keyPrefix + name;
		var text = LocalizationService.Get(key);
		if (text != key) return text;
		return string.IsNullOrEmpty(discriminator) ? type.Name : discriminator;
	}
}
