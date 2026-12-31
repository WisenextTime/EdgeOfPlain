using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.MapEditor.Services;

public sealed record TriggerTypeOption(Type Type, string Discriminator, string Label);

/// <summary>
/// Lists the trigger event, condition, action and region-shape types the core schema accepts. The lists
/// come from the session's schema registry rather than from the built-in definitions, so a type
/// registered by a mod shows up in the editor's add menus without an editor change.
/// </summary>
public sealed class TriggerTypeCatalog(EditorSession session)
{
    public IReadOnlyList<TriggerTypeOption> GetEvents()
        => Build<TriggerEventDef>("Trigger.Event.");

    public IReadOnlyList<TriggerTypeOption> GetConditions()
        => Build<TriggerConditionDef>("Trigger.Condition.");

    public IReadOnlyList<TriggerTypeOption> GetActions()
        => Build<TriggerActionDef>("Trigger.Action.");

    public IReadOnlyList<TriggerTypeOption> GetRegionShapes()
        => Build<RegionShapeDef>("Trigger.Shape.");

    public string EventLabel(Type type) => LabelFor<TriggerEventDef>(type, "Trigger.Event.");

    public string ConditionLabel(Type type) => LabelFor<TriggerConditionDef>(type, "Trigger.Condition.");

    public string ActionLabel(Type type) => LabelFor<TriggerActionDef>(type, "Trigger.Action.");

    public string ShapeLabel(Type type) => LabelFor<RegionShapeDef>(type, "Trigger.Shape.");

    private IReadOnlyList<TriggerTypeOption> Build<TBase>(string keyPrefix)
    {
        var options = new List<TriggerTypeOption>();
        foreach (var entry in session.Content.Schema.BuildDerivedTypes<TBase>())
        {
            var discriminator = entry.Discriminator ?? string.Empty;
            options.Add(new TriggerTypeOption(entry.DerivedType, discriminator, Label(keyPrefix, discriminator, entry.DerivedType)));
        }

        return options;
    }

    private string LabelFor<TBase>(Type type, string keyPrefix)
    {
        foreach (var entry in session.Content.Schema.BuildDerivedTypes<TBase>())
        {
            if (entry.DerivedType == type)
                return Label(keyPrefix, entry.Discriminator ?? string.Empty, type);
        }

        return type.Name;
    }

    private string Label(string keyPrefix, string discriminator, Type type)
    {
        var name = string.IsNullOrEmpty(discriminator)
            ? type.Name
            : char.ToUpperInvariant(discriminator[0]) + discriminator[1..];
        var key = keyPrefix + name;
        var text = LocalizationService.Get(key);
        if (text != key) return text;

        if (!string.IsNullOrEmpty(discriminator))
        {
            var kind = keyPrefix switch
            {
                "Trigger.Event." => "event",
                "Trigger.Condition." => "condition",
                "Trigger.Action." => "action",
                "Trigger.Shape." => "shape",
                _ => null,
            };
            if (kind is not null)
            {
                var modKey = $"trigger-{kind}-{discriminator}";
                var targetLanguage = LocalizationService.CurrentCode == "zh-Hans" ? "zh-CN" : "en";
                if (session.Content.Localization.TryGetBundle(targetLanguage, out var bundle) &&
                    bundle.HasMessage(modKey))
                {
                    session.Content.Localization.SetLanguage(targetLanguage);
                    var localized = session.Content.Localization.GetMessage(modKey);
                    if (!string.IsNullOrEmpty(localized) && !string.Equals(localized, modKey, StringComparison.Ordinal))
                        return localized;
                }
            }
        }

        return string.IsNullOrEmpty(discriminator) ? type.Name : discriminator;
    }
}
