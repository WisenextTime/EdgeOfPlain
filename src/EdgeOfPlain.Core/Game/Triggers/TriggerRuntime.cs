using System;
using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Triggers;

public sealed class TriggerRuntime
{
	public const int MaxCallDepth = 64;

	private readonly bool[] _enabled;
	private readonly long[] _firedCounts;
	private readonly TriggerValue[] _variables;
	private readonly List<TriggerOccurrence> _occurrences = [];

	internal TriggerRuntime(TriggerProgram program)
	{
		ArgumentNullException.ThrowIfNull(program);
		Program = program;
		_enabled = new bool[program.Triggers.Count];
		_firedCounts = new long[program.Triggers.Count];
		_variables = new TriggerValue[program.Variables.Count];

		for (var i = 0; i < program.Triggers.Count; i++)
			_enabled[i] = program.Triggers[i].InitiallyEnabled;
		for (var i = 0; i < program.Variables.Count; i++)
			_variables[i] = program.Variables[i].InitialValue;
	}

	public TriggerProgram Program { get; }

	public void Step(GameWorld world)
	{
		ArgumentNullException.ThrowIfNull(world);

		for (var i = 0; i < Program.Triggers.Count; i++)
		{
			if (!_enabled[i]) continue;

			var trigger = Program.Triggers[i];
			foreach (var triggerEvent in trigger.Events)
			{
				if (!_enabled[i]) break;

				_occurrences.Clear();
				var collectionContext = new TriggerContext(world, Program, this, i, UnitId.Invalid, 0);
				triggerEvent.CollectOccurrences(in collectionContext, _occurrences);

				for (var j = 0; j < _occurrences.Count; j++)
				{
					if (!_enabled[i]) break;

					var occurrence = _occurrences[j];
					var context = new TriggerContext(world, Program, this, i, occurrence.Subject, 0);
					if (!PassesConditions(in context, trigger)) continue;

					_firedCounts[i]++;
					foreach (var action in trigger.Actions) action.Execute(in context);

					if (trigger.Mode == TriggerMode.Once)
					{
						_enabled[i] = false;
						break;
					}
				}
			}
		}
	}

	internal void ExecuteCalled(in TriggerContext caller, int targetIndex)
	{
		if ((uint)targetIndex >= (uint)Program.Triggers.Count) return;
		if (!_enabled[targetIndex]) return;
		if (caller.CallDepth >= MaxCallDepth) return;

		var target = Program.Triggers[targetIndex];
		_firedCounts[targetIndex]++;

		var context = new TriggerContext(
			caller.World,
			Program,
			this,
			targetIndex,
			caller.Subject,
			caller.CallDepth + 1);

		foreach (var action in target.Actions) action.Execute(in context);

		if (target.Mode == TriggerMode.Once)
			_enabled[targetIndex] = false;
	}

	public bool IsEnabled(int triggerIndex)
	{
		ValidateTriggerIndex(triggerIndex);
		return _enabled[triggerIndex];
	}

	public TriggerState GetState(int triggerIndex)
	{
		ValidateTriggerIndex(triggerIndex);
		return new TriggerState(_enabled[triggerIndex], _firedCounts[triggerIndex]);
	}

	public TriggerValue GetVariable(int variableIndex)
	{
		ValidateVariableIndex(variableIndex);
		return _variables[variableIndex];
	}

	public void SetVariable(int variableIndex, in TriggerValue value)
	{
		ValidateVariableIndex(variableIndex);
		var variable = Program.Variables[variableIndex];
		if (value.Type != variable.Type)
			throw new InvalidOperationException(
				$"Variable '{variable.Id}' expects {variable.Type}, but received {value.Type}.");

		_variables[variableIndex] = value;
	}

	public TriggerRuntimeState CaptureState()
		=> new((bool[])_enabled.Clone(), (long[])_firedCounts.Clone(), (TriggerValue[])_variables.Clone());

	public void RestoreState(TriggerRuntimeState state)
	{
		ArgumentNullException.ThrowIfNull(state);
		if (state.Enabled is null || state.FiredCounts is null || state.Variables is null ||
		    state.Enabled.Length != _enabled.Length ||
		    state.FiredCounts.Length != _firedCounts.Length ||
		    state.Variables.Length != _variables.Length)
			throw new InvalidDataException("Trigger state does not match the map definition.");

		for (var i = 0; i < state.FiredCounts.Length; i++)
			if (state.FiredCounts[i] < 0)
				throw new InvalidDataException($"Trigger '{Program.Triggers[i].Id}' has a negative fired count.");
		for (var i = 0; i < state.Variables.Length; i++)
			if (state.Variables[i].Type != Program.Variables[i].Type)
				throw new InvalidDataException(
					$"Variable '{Program.Variables[i].Id}' has type {state.Variables[i].Type}, " +
					$"but the map definition expects {Program.Variables[i].Type}.");

		Array.Copy(state.Enabled, _enabled, _enabled.Length);
		Array.Copy(state.FiredCounts, _firedCounts, _firedCounts.Length);
		Array.Copy(state.Variables, _variables, _variables.Length);
	}

	private static bool PassesConditions(in TriggerContext context, CompiledTrigger trigger)
	{
		foreach (var condition in trigger.Conditions)
			if (!condition.Evaluate(in context))
				return false;

		return true;
	}

	private void ValidateTriggerIndex(int triggerIndex)
	{
		if ((uint)triggerIndex >= (uint)Program.Triggers.Count)
			throw new ArgumentOutOfRangeException(nameof(triggerIndex));
	}

	private void ValidateVariableIndex(int variableIndex)
	{
		if ((uint)variableIndex >= (uint)Program.Variables.Count)
			throw new ArgumentOutOfRangeException(nameof(variableIndex));
	}
}
