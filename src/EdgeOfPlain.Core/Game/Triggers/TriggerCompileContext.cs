using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;

namespace EdgeOfPlain.Core.Game.Triggers;

public sealed class TriggerCompileContext
{
	private readonly List<TriggerDiagnostic> _diagnostics;
	private readonly CompiledVariable[] _variables;
	private readonly Dictionary<string, int> _variablesById;
	private readonly CompiledRegion[] _regions;
	private readonly Dictionary<string, int> _regionsById;
	private readonly Dictionary<string, int> _triggersById;
	private readonly List<int>[] _adjacency;
	private readonly int[] _incomingCalls;

	internal TriggerCompileContext(
		int triggerIndex,
		string triggerId,
		string triggerLabel,
		List<TriggerDiagnostic> diagnostics,
		CompiledVariable[] variables,
		Dictionary<string, int> variablesById,
		CompiledRegion[] regions,
		Dictionary<string, int> regionsById,
		Dictionary<string, int> triggersById,
		List<int>[] adjacency,
		int[] incomingCalls,
		ContentStore contentStore,
		LocalizationStore localization)
	{
		TriggerIndex = triggerIndex;
		TriggerId = triggerId;
		TriggerLabel = triggerLabel;
		_diagnostics = diagnostics;
		_variables = variables;
		_variablesById = variablesById;
		_regions = regions;
		_regionsById = regionsById;
		_triggersById = triggersById;
		_adjacency = adjacency;
		_incomingCalls = incomingCalls;
		ContentStore = contentStore;
		Localization = localization;
	}

	public int TriggerIndex { get; }
	public string TriggerId { get; }
	public string TriggerLabel { get; }
	public ContentStore ContentStore { get; }
	public LocalizationStore Localization { get; }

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
		_diagnostics.Add(new TriggerDiagnostic(TriggerDiagnosticSeverity.Error, "trigger-error", message, TriggerId));
	}

	public void AddError(string code, string message)
	{
		ArgumentNullException.ThrowIfNull(code);
		ArgumentNullException.ThrowIfNull(message);
		_diagnostics.Add(new TriggerDiagnostic(TriggerDiagnosticSeverity.Error, code, message, TriggerId));
	}
}
