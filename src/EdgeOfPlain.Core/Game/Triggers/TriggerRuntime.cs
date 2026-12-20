using System;
using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Triggers;

public sealed class TriggerRuntime : IWorldSnapshotParticipant
{
	public const string SnapshotSectionId = "core:triggers";
	public const int MaxCallDepth = 64;

	private readonly bool[] _enabled;
	private readonly long[] _firedCounts;
	private readonly TriggerValue[] _variables;
	private readonly List<TriggerOccurrence> _occurrences = [];

	public string SectionId => SnapshotSectionId;

	public void WriteSnapshot(WorldSnapshotWriter snapshotWriter, GameWorld world)
	{
		var writer = snapshotWriter.Writer;
		writer.Write(_enabled.Length);
		foreach (var enabled in _enabled) writer.Write(enabled);
		writer.Write(_firedCounts.Length);
		foreach (var firedCount in _firedCounts) writer.Write(firedCount);
		writer.Write(_variables.Length);
		foreach (var variable in _variables)
		{
			writer.Write((byte)variable.Type);
			switch (variable.Type)
			{
				case TriggerVariableType.Bool:
					writer.Write(variable.BoolValue);
					break;
				case TriggerVariableType.Integer:
					writer.Write(variable.IntValue);
					break;
				default:
					throw new InvalidDataException("Invalid trigger variable state.");
			}
		}
	}

	public void ReadSnapshot(WorldSnapshotReader snapshotReader, GameWorld world)
	{
		var reader = snapshotReader.Reader;
		var enabled = new bool[snapshotReader.ReadCount(sizeof(bool))];
		for (var i = 0; i < enabled.Length; i++)
		{
			var value = reader.ReadByte();
			if (value > 1) throw new InvalidDataException("Invalid trigger enabled state.");
			enabled[i] = value != 0;
		}

		var firedCounts = new long[snapshotReader.ReadCount(sizeof(long))];
		for (var i = 0; i < firedCounts.Length; i++)
		{
			firedCounts[i] = reader.ReadInt64();
			if (firedCounts[i] < 0) throw new InvalidDataException("Invalid trigger fired count.");
		}

		var variables = new TriggerValue[snapshotReader.ReadCount(sizeof(byte) + sizeof(bool))];
		for (var i = 0; i < variables.Length; i++)
		{
			var rawType = reader.ReadByte();
			variables[i] = rawType switch
			{
				0 => TriggerValue.FromBool(reader.ReadBoolean()),
				1 => TriggerValue.FromInt(reader.ReadInt64()),
				_ => throw new InvalidDataException("Invalid trigger variable state."),
			};
		}

		RestoreState(new TriggerRuntimeState(enabled, firedCounts, variables));
	}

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

	public void ExecuteCalled(in TriggerContext caller, int targetIndex)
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
