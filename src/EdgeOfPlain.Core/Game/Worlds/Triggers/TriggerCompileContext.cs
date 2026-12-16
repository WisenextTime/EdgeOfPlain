using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace EdgeOfPlain.Core.Game.Worlds.Triggers;

public sealed class TriggerCompileContext
{
	private readonly List<string> _errors;
	private readonly CompiledVariable[] _variables;
	private readonly Dictionary<string, int> _variablesById;
	private readonly CompiledRegion[] _regions;
	private readonly Dictionary<string, int> _regionsById;
	private readonly Dictionary<string, int> _triggersById;
	private readonly List<int>[] _adjacency;
	private readonly int[] _incomingCalls;

	internal TriggerCompileContext(
		int triggerIndex,
		string triggerLabel,
		List<string> errors,
		CompiledVariable[] variables,
		Dictionary<string, int> variablesById,
		CompiledRegion[] regions,
		Dictionary<string, int> regionsById,
		Dictionary<string, int> triggersById,
		List<int>[] adjacency,
		int[] incomingCalls)
	{
		TriggerIndex = triggerIndex;
		TriggerLabel = triggerLabel;
		_errors = errors;
		_variables = variables;
		_variablesById = variablesById;
		_regions = regions;
		_regionsById = regionsById;
		_triggersById = triggersById;
		_adjacency = adjacency;
		_incomingCalls = incomingCalls;
	}

	public int TriggerIndex { get; }
	public string TriggerLabel { get; }

	public bool TryGetVariable(string id, [MaybeNullWhen(false)] out CompiledVariable variable)
	{
		if (_variablesById.TryGetValue(id, out var index))
		{
			variable = _variables[index];
			return true;
		}

		variable = null;
		return false;
	}

	public bool TryGetRegion(string id, [MaybeNullWhen(false)] out CompiledRegion region)
	{
		if (_regionsById.TryGetValue(id, out var index))
		{
			region = _regions[index];
			return true;
		}

		region = null;
		return false;
	}

	public bool TryGetTrigger(string id, out int triggerIndex)
		=> _triggersById.TryGetValue(id, out triggerIndex);

	public void RecordCall(int targetTriggerIndex)
	{
		if ((uint)targetTriggerIndex >= (uint)_incomingCalls.Length)
			throw new ArgumentOutOfRangeException(nameof(targetTriggerIndex));

		_adjacency[TriggerIndex].Add(targetTriggerIndex);
		_incomingCalls[targetTriggerIndex]++;
	}

	public void AddError(string message)
	{
		ArgumentNullException.ThrowIfNull(message);
		_errors.Add(message);
	}
}
