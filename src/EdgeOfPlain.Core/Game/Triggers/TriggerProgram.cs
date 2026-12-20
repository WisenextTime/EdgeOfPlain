using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Maps;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Triggers;

public sealed class TriggerProgram
{
	internal TriggerProgram(
		CompiledRegion[] regions,
		CompiledTrigger[] triggers,
		CompiledVariable[] variables,
		string[] warnings)
	{
		Regions = regions;
		Triggers = triggers;
		Variables = variables;
		Warnings = warnings;
	}

	public IReadOnlyList<CompiledRegion> Regions { get; }
	public IReadOnlyList<CompiledTrigger> Triggers { get; }
	public IReadOnlyList<CompiledVariable> Variables { get; }
	public IReadOnlyList<string> Warnings { get; }

	public static TriggerProgram Compile(Map map, GameContent content)
	{
		ArgumentNullException.ThrowIfNull(content);
		return content.Triggers.CompileOrThrow(map, content.Store, content.Localization);
	}
}

public sealed class CompiledRegion
{
	internal CompiledRegion(int index, string id, RegionShapeDef shape)
	{
		Index = index;
		Id = id;
		Shape = shape;
	}

	public int Index { get; }
	public string Id { get; }
	public RegionShapeDef Shape { get; }

	public bool Contains(Vector2d point) => Shape.Contains(point);
}

public sealed class CompiledVariable
{
	internal CompiledVariable(int index, string id, TriggerValue initialValue)
	{
		Index = index;
		Id = id;
		InitialValue = initialValue;
	}

	public int Index { get; }
	public string Id { get; }
	public TriggerValue InitialValue { get; }
	public TriggerVariableType Type => InitialValue.Type;
}

public sealed class CompiledTrigger
{
	internal CompiledTrigger(
		int index,
		string id,
		TriggerMode mode,
		bool initiallyEnabled,
		ITriggerEvent[] events,
		ITriggerCondition[] conditions,
		ITriggerAction[] actions)
	{
		Index = index;
		Id = id;
		Mode = mode;
		InitiallyEnabled = initiallyEnabled;
		Events = events;
		Conditions = conditions;
		Actions = actions;
	}

	public int Index { get; }
	public string Id { get; }
	public TriggerMode Mode { get; }
	public bool InitiallyEnabled { get; }
	public IReadOnlyList<ITriggerEvent> Events { get; }
	public IReadOnlyList<ITriggerCondition> Conditions { get; }
	public IReadOnlyList<ITriggerAction> Actions { get; }
}
