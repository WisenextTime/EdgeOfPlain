using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Triggers;
using EdgeOfPlain.MapEditor.Models;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>
/// Validates the trigger layer by running Core's <see cref="TriggerRegistry.Compile"/> directly, so
/// editor diagnostics always match what the game accepts.
/// </summary>
public static class TriggerValidator
{
    public static IReadOnlyList<string> Validate(EditorSession session, MapDocument document)
    {
        session.Content.Localization.SetLanguage(LocalizationService.CurrentCode == "zh-Hans" ? "zh-CN" : "en");

        var map = new Map(1, 1);
        map.Regions.AddRange(document.Regions);
        map.Variables.AddRange(document.Variables);
        map.Triggers.AddRange(document.Triggers);

        var result = session.Content.Triggers.Compile(
            map,
            session.Content.Store,
            session.Content.Localization,
            new TriggerCompileOptions
            {
                HasPreservedExternalEvents = document.HasHiddenTriggerEvents,
            });

        return result.Diagnostics.Select(d => d.Message).ToList();
    }
}
