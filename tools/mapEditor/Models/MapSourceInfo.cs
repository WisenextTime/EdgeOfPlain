using System.Collections.Generic;
using System.Text.Json.Nodes;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.MapEditor.Models;

internal sealed class MapSourceEntry
{
    public MapSourceEntry(JsonObject raw, object? known)
    {
        Raw = raw;
        Known = known;
    }

    public JsonObject Raw { get; }

    public object? Known { get; }
}

internal sealed class TriggerSourceInfo(JsonObject raw)
{
    public JsonObject Raw { get; } = raw;

    public List<MapSourceEntry> Events { get; } = [];

    public List<MapSourceEntry> Conditions { get; } = [];

    public List<MapSourceEntry> Actions { get; } = [];
}

internal sealed class MapSourceInfo
{
    public List<MapSourceEntry> Regions { get; } = [];

    public List<MapSourceEntry> Variables { get; } = [];

    public List<MapSourceEntry> Triggers { get; } = [];

    public Dictionary<TriggerDef, TriggerSourceInfo> TriggerDetails { get; } =
        new(ReferenceEqualityComparer.Instance);
}
