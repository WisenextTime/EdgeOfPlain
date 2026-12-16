using System.Collections.Generic;
using EdgeOfPlain.Core.Content.Behaviors;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Worlds.Triggers;

internal sealed class MapStartEvent : ITriggerEvent
{
	public void CollectOccurrences(in TriggerContext context, List<TriggerOccurrence> output)
	{
		if (context.Tick == 1)
			output.Add(new TriggerOccurrence(UnitId.Invalid));
	}
}

internal sealed class NeverEvent : ITriggerEvent
{
	public void CollectOccurrences(in TriggerContext context, List<TriggerOccurrence> output)
	{
	}
}

internal sealed class VariableCompareCondition(
	int variableIndex,
	TriggerComparison comparison,
	TriggerValue expected) : ITriggerCondition
{
	public bool Evaluate(in TriggerContext context)
	{
		var current = context.Runtime.GetVariable(variableIndex);

		if (expected.Type == TriggerVariableType.Bool)
		{
			var equal = current.Type == TriggerVariableType.Bool && current.BoolValue == expected.BoolValue;
			return comparison == TriggerComparison.Equal ? equal : !equal;
		}

		var left = current.AsInt;
		var right = expected.IntValue;
		return comparison switch
		{
			TriggerComparison.Equal => left == right,
			TriggerComparison.NotEqual => left != right,
			TriggerComparison.Greater => left > right,
			TriggerComparison.GreaterOrEqual => left >= right,
			TriggerComparison.Less => left < right,
			TriggerComparison.LessOrEqual => left <= right,
			_ => false,
		};
	}
}

internal sealed class SpawnUnitAction(
	EntityDef definition,
	Vector2d position,
	int owner,
	Fixed64 rotation) : ITriggerAction
{
	public void Execute(in TriggerContext context)
	{
		var transform = new TransformComponent
		{
			Position = position,
			PreviousPosition = position,
			Rotation = rotation,
			PreviousRotation = rotation,
		};

		context.World.Commands.Enqueue(new SpawnEntityCommand(definition, transform)
		{
			WorldKey = context.World.Key,
			PlayerId = owner,
		});
	}
}

internal sealed class SetVariableAction(int variableIndex, TriggerValue value) : ITriggerAction
{
	public void Execute(in TriggerContext context)
		=> context.Runtime.SetVariable(variableIndex, in value);
}

internal sealed class CallTriggerAction(int targetIndex) : ITriggerAction
{
	public void Execute(in TriggerContext context)
		=> context.Runtime.ExecuteCalled(in context, targetIndex);
}
