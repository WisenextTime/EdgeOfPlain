using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using Tomlyn.Model;

namespace EdgeOfPlain.MapEditor.Models;

internal sealed class MapSourceEntry
{
    public MapSourceEntry(TomlTable raw, object? known)
    {
        Raw = raw;
        Known = known;
    }

    public TomlTable Raw { get; }

    public object? Known { get; }
}

internal sealed class TriggerSourceInfo(TomlTable raw)
{
    public TomlTable Raw { get; } = raw;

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
