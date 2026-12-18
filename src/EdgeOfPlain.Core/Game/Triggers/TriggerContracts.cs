using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Triggers;

public readonly record struct TriggerOccurrence(UnitId Subject);

public interface ITriggerEvent
{
	void CollectOccurrences(in TriggerContext context, List<TriggerOccurrence> output);
}

public interface ITriggerCondition
{
	bool Evaluate(in TriggerContext context);
}

public interface ITriggerAction
{
	void Execute(in TriggerContext context);
}

public ref struct TriggerContext
{
	public TriggerContext(
		GameWorld world,
		TriggerProgram program,
		TriggerRuntime runtime,
		int triggerIndex,
		UnitId subject,
		int callDepth)
	{
		World = world;
		Program = program;
		Runtime = runtime;
		TriggerIndex = triggerIndex;
		Subject = subject;
		CallDepth = callDepth;
		Tick = world.Tick;
	}

	public GameWorld World { get; }
	public TriggerProgram Program { get; }
	public TriggerRuntime Runtime { get; }
	public int TriggerIndex { get; }
	public UnitId Subject { get; }
	public int CallDepth { get; }
	public long Tick { get; }
}

public readonly record struct TriggerState(bool Enabled, long FiredCount);

public sealed record TriggerRuntimeState(bool[] Enabled, long[] FiredCounts, TriggerValue[] Variables);
