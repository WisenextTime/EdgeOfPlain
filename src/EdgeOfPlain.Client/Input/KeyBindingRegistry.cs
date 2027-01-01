using System;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Client.Api.Input;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Serialization;
using Tomlyn;

namespace EdgeOfPlain.Client.Input;

public sealed class KeyBindingRegistry
{
	private readonly List<KeyBindingEntry> _defaults = [];
	private readonly List<KeyBindingEntry> _userBindings = [];
	private readonly HashSet<(string ActionId, InputTrigger Trigger)> _overridden = new(TriggeredKeyComparer.Instance);
	private readonly HashSet<(string ActionId, InputTrigger Trigger)> _emittedBuffer = new(TriggeredKeyComparer.Instance);

	public IReadOnlyList<KeyBindingEntry> DefaultBindings => _defaults;

	public IReadOnlyList<KeyBindingEntry> Bindings => BuildEffectiveBindings();

	public void SetDefault(
		Key key,
		string actionId,
		KeyModifiers modifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		=> SetDefault(InputChord.FromKey(key, modifiers), actionId, trigger);

	public void SetDefault(
		MouseButton button,
		string actionId,
		KeyModifiers modifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		=> SetDefault(InputChord.FromMouse(button, modifiers), actionId, trigger);

	public void SetDefault(InputChord chord, string actionId, InputTrigger trigger = InputTrigger.Pressed)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		RemoveEntries(_defaults, actionId, trigger);
		_defaults.Add(new KeyBindingEntry(chord, actionId, trigger));
	}

	public void AddDefault(InputChord chord, string actionId, InputTrigger trigger = InputTrigger.Pressed)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		AddUnique(_defaults, new KeyBindingEntry(chord, actionId, trigger));
	}

	public bool RemoveDefault(string actionId, InputTrigger? trigger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		return RemoveEntries(_defaults, actionId, trigger) > 0;
	}

	public bool RemoveDefault(InputChord chord, string? actionId = null, InputTrigger? trigger = null)
	{
		var removed = 0;
		for (var i = _defaults.Count - 1; i >= 0; i--)
		{
			var entry = _defaults[i];
			if (entry.Chord != chord) continue;
			if (actionId is not null && !string.Equals(entry.ActionId, actionId, StringComparison.OrdinalIgnoreCase)) continue;
			if (trigger is { } expectedTrigger && entry.Trigger != expectedTrigger) continue;

			_defaults.RemoveAt(i);
			removed++;
		}

		return removed > 0;
	}

	public void ClearDefaults() => _defaults.Clear();

	public bool HasCustomBinding(string actionId, InputTrigger? trigger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);

		if (trigger is { } specific)
			return _overridden.Contains((actionId, specific));

		foreach (var candidate in _overridden)
		{
			if (string.Equals(candidate.ActionId, actionId, StringComparison.OrdinalIgnoreCase))
				return true;
		}

		return false;
	}

	public bool ResetToDefault(string actionId, InputTrigger? trigger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);

		var removed = RemoveEntries(_userBindings, actionId, trigger) > 0;

		if (trigger is { } specific)
		{
			removed |= _overridden.Remove((actionId, specific));
			return removed;
		}

		var toRemove = new List<(string ActionId, InputTrigger Trigger)>();
		foreach (var candidate in _overridden)
		{
			if (string.Equals(candidate.ActionId, actionId, StringComparison.OrdinalIgnoreCase))
				toRemove.Add(candidate);
		}

		for (var i = 0; i < toRemove.Count; i++)
			removed |= _overridden.Remove(toRemove[i]);

		return removed;
	}

	public void ResetAllToDefaults()
	{
		_userBindings.Clear();
		_overridden.Clear();
	}

	public IDisposable AttachDefaultsSource(ActionCommandRegistry actions)
	{
		ArgumentNullException.ThrowIfNull(actions);

		var existing = actions.GetDefaultBindings();
		for (var i = 0; i < existing.Count; i++)
		{
			var entry = existing[i];
			SetDefault(entry.Chord, entry.ActionId, entry.Trigger);
		}

		void OnDefaultBindingChanged(ActionDefaultBindingChange change)
		{
			if (change.CurrentChord is { } chord)
				SetDefault(chord, change.ActionId, change.Trigger);
			else
				RemoveDefault(change.ActionId, change.Trigger);
		}

		actions.DefaultBindingChanged += OnDefaultBindingChanged;
		return new Subscription(() => actions.DefaultBindingChanged -= OnDefaultBindingChanged);
	}

	public void Bind(
		Key key,
		string actionId,
		KeyModifiers modifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		=> Bind(InputChord.FromKey(key, modifiers), actionId, trigger);

	public void Bind(
		MouseButton button,
		string actionId,
		KeyModifiers modifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		=> Bind(InputChord.FromMouse(button, modifiers), actionId, trigger);

	public void Bind(InputChord chord, string actionId, InputTrigger trigger = InputTrigger.Pressed)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		_overridden.Add((actionId, trigger));
		AddUnique(_userBindings, new KeyBindingEntry(chord, actionId, trigger));
	}

	public void Rebind(string actionId, InputChord newChord, InputTrigger trigger = InputTrigger.Pressed)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		RemoveEntries(_userBindings, actionId, trigger);
		_overridden.Add((actionId, trigger));
		_userBindings.Add(new KeyBindingEntry(newChord, actionId, trigger));
	}

	public bool Unbind(InputChord chord, string? actionId = null, InputTrigger? trigger = null)
	{
		var removedAny = false;

		var matchedDefaults = new List<(string ActionId, InputTrigger Trigger)>();
		for (var i = 0; i < _defaults.Count; i++)
		{
			var entry = _defaults[i];
			if (_overridden.Contains((entry.ActionId, entry.Trigger))) continue;
			if (entry.Chord != chord) continue;
			if (actionId is not null && !string.Equals(entry.ActionId, actionId, StringComparison.OrdinalIgnoreCase)) continue;
			if (trigger is { } expectedTrigger && entry.Trigger != expectedTrigger) continue;

			var key = (entry.ActionId, entry.Trigger);
			if (!matchedDefaults.Any(k => TriggeredKeyComparer.Instance.Equals(k, key)))
				matchedDefaults.Add(key);
		}

		for (var i = 0; i < matchedDefaults.Count; i++)
		{
			var (matchedActionId, matchedTrigger) = matchedDefaults[i];
			for (var j = 0; j < _defaults.Count; j++)
			{
				var defaultEntry = _defaults[j];
				if (defaultEntry.Trigger != matchedTrigger) continue;
				if (!string.Equals(defaultEntry.ActionId, matchedActionId, StringComparison.OrdinalIgnoreCase)) continue;
				if (defaultEntry.Chord == chord) continue;

				AddUnique(_userBindings, defaultEntry);
			}

			_overridden.Add((matchedActionId, matchedTrigger));
			removedAny = true;
		}

		for (var i = _userBindings.Count - 1; i >= 0; i--)
		{
			var entry = _userBindings[i];
			if (entry.Chord != chord) continue;
			if (actionId is not null && !string.Equals(entry.ActionId, actionId, StringComparison.OrdinalIgnoreCase)) continue;
			if (trigger is { } expectedTrigger && entry.Trigger != expectedTrigger) continue;

			_userBindings.RemoveAt(i);
			removedAny = true;
		}

		return removedAny;
	}

	public bool UnbindAction(string actionId, InputTrigger? trigger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);

		var removed = false;
		foreach (var candidate in Enum.GetValues<InputTrigger>())
		{
			if (trigger is { } expected && candidate != expected) continue;

			var hadUser = RemoveEntries(_userBindings, actionId, candidate) > 0;
			var hadDefault = HasDefaultEntry(actionId, candidate);
			var wasEffectiveDefault = hadDefault && !_overridden.Contains((actionId, candidate));

			if (hadDefault || hadUser)
				_overridden.Add((actionId, candidate));

			removed |= hadUser || wasEffectiveDefault;
		}

		return removed;
	}

	public IReadOnlyList<InputChord> GetBindingsForAction(string actionId, InputTrigger? trigger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);

		var effective = BuildEffectiveBindings();
		var result = new List<InputChord>();
		for (var i = 0; i < effective.Count; i++)
		{
			var entry = effective[i];
			if (!string.Equals(entry.ActionId, actionId, StringComparison.OrdinalIgnoreCase)) continue;
			if (trigger is { } expectedTrigger && entry.Trigger != expectedTrigger) continue;
			result.Add(entry.Chord);
		}

		return result;
	}

	public IReadOnlyList<string> GetActionsForChord(InputChord chord, InputTrigger? trigger = null)
	{
		var effective = BuildEffectiveBindings();
		var result = new List<string>();
		for (var i = 0; i < effective.Count; i++)
		{
			var entry = effective[i];
			if (entry.Chord != chord) continue;
			if (trigger is { } expectedTrigger && entry.Trigger != expectedTrigger) continue;
			result.Add(entry.ActionId);
		}

		return result;
	}

	public bool IsActionTriggered(string actionId, IInputState input, InputTrigger trigger = InputTrigger.Pressed)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		ArgumentNullException.ThrowIfNull(input);

		var effective = BuildEffectiveBindings();
		for (var i = 0; i < effective.Count; i++)
		{
			var entry = effective[i];
			if (entry.Trigger != trigger) continue;
			if (!string.Equals(entry.ActionId, actionId, StringComparison.OrdinalIgnoreCase)) continue;
			if (entry.Chord.IsTriggered(input, entry.Trigger))
				return true;
		}

		return false;
	}

	public int Evaluate(IInputState input, List<TriggeredAction> results)
	{
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(results);

		results.Clear();
		if (_defaults.Count == 0 && _userBindings.Count == 0) return 0;

		_emittedBuffer.Clear();
		EvaluateSource(_defaults, skipOverridden: true, input, _emittedBuffer, results);
		EvaluateSource(_userBindings, skipOverridden: false, input, _emittedBuffer, results);

		return results.Count;
	}

	public void LoadFromToml(string toml, bool clearExisting = false)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(toml);

		var document = TomlSerializer.Deserialize<KeyBindingDocument>(toml, SchemaRegistry.DefaultOptions);
		if (clearExisting) ResetAllToDefaults();
		if (document?.Bindings is null) return;

		foreach (var (actionId, chordSpecs) in document.Bindings)
		{
			if (string.IsNullOrWhiteSpace(actionId) || chordSpecs is null) continue;

			if (chordSpecs.Length == 0)
			{
				RemoveEntries(_userBindings, actionId, InputTrigger.Pressed);
				_overridden.Add((actionId, InputTrigger.Pressed));
				continue;
			}

			foreach (var spec in chordSpecs)
			{
				if (!TryParseBindingSpec(spec, out var chord, out var trigger))
					throw new FormatException($"Invalid key binding specification '{spec}' for action '{actionId}'.");

				Bind(chord, actionId, trigger);
			}
		}
	}

	public string ToToml(bool overridesOnly = false)
	{
		var bindings = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

		if (overridesOnly)
		{
			foreach (var (actionId, trigger) in _overridden)
			{
				if (!bindings.ContainsKey(actionId))
					bindings[actionId] = [];

				var specs = _userBindings
					.Where(entry => entry.Trigger == trigger && string.Equals(entry.ActionId, actionId, StringComparison.OrdinalIgnoreCase))
					.Select(FormatBindingSpec);

				bindings[actionId] = [.. bindings[actionId], .. specs];
			}
		}
		else
		{
			var effective = BuildEffectiveBindings();
			foreach (var group in effective.GroupBy(static entry => entry.ActionId, StringComparer.OrdinalIgnoreCase))
				bindings[group.Key] = group.Select(FormatBindingSpec).ToArray();
		}

		return TomlSerializer.Serialize(new KeyBindingDocument { Bindings = bindings }, SchemaRegistry.DefaultOptions);
	}

	public void Clear(bool includeDefaults = true)
	{
		_userBindings.Clear();
		_overridden.Clear();
		if (includeDefaults) _defaults.Clear();
	}

	private List<KeyBindingEntry> BuildEffectiveBindings()
	{
		var result = new List<KeyBindingEntry>(_defaults.Count + _userBindings.Count);
		for (var i = 0; i < _defaults.Count; i++)
		{
			var entry = _defaults[i];
			if (_overridden.Contains((entry.ActionId, entry.Trigger))) continue;
			result.Add(entry);
		}

		for (var i = 0; i < _userBindings.Count; i++)
		{
			var entry = _userBindings[i];
			if (!_overridden.Contains((entry.ActionId, entry.Trigger))) continue;
			result.Add(entry);
		}

		return result;
	}

	private void EvaluateSource(
		List<KeyBindingEntry> source,
		bool skipOverridden,
		IInputState input,
		HashSet<(string ActionId, InputTrigger Trigger)> emitted,
		List<TriggeredAction> results)
	{
		for (var i = 0; i < source.Count; i++)
		{
			var entry = source[i];
			if (skipOverridden && _overridden.Contains((entry.ActionId, entry.Trigger))) continue;
			if (!entry.Chord.IsTriggered(input, entry.Trigger)) continue;
			if (!emitted.Add((entry.ActionId, entry.Trigger))) continue;

			results.Add(new TriggeredAction(entry.ActionId, entry.Trigger, entry.Chord));
		}
	}

	private bool HasDefaultEntry(string actionId, InputTrigger trigger)
	{
		for (var i = 0; i < _defaults.Count; i++)
		{
			var entry = _defaults[i];
			if (entry.Trigger == trigger && string.Equals(entry.ActionId, actionId, StringComparison.OrdinalIgnoreCase))
				return true;
		}

		return false;
	}

	private static void AddUnique(List<KeyBindingEntry> target, KeyBindingEntry candidate)
	{
		for (var i = 0; i < target.Count; i++)
		{
			var existing = target[i];
			if (existing.Chord == candidate.Chord &&
			    existing.Trigger == candidate.Trigger &&
			    string.Equals(existing.ActionId, candidate.ActionId, StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
		}

		target.Add(candidate);
	}

	private static int RemoveEntries(List<KeyBindingEntry> target, string actionId, InputTrigger? trigger)
	{
		var removed = 0;
		for (var i = target.Count - 1; i >= 0; i--)
		{
			var entry = target[i];
			if (!string.Equals(entry.ActionId, actionId, StringComparison.OrdinalIgnoreCase)) continue;
			if (trigger is { } expectedTrigger && entry.Trigger != expectedTrigger) continue;

			target.RemoveAt(i);
			removed++;
		}

		return removed;
	}

	private static string FormatBindingSpec(KeyBindingEntry entry)
		=> entry.Trigger switch
		{
			InputTrigger.Pressed => entry.Chord.ToString(),
			InputTrigger.Held => $"{entry.Chord}@held",
			InputTrigger.Released => $"{entry.Chord}@released",
			_ => entry.Chord.ToString(),
		};

	private static bool TryParseBindingSpec(string? spec, out InputChord chord, out InputTrigger trigger)
	{
		chord = default;
		trigger = InputTrigger.Pressed;
		if (string.IsNullOrWhiteSpace(spec)) return false;

		var trimmed = spec.Trim();
		var separatorIndex = trimmed.IndexOf('@');
		if (separatorIndex >= 0)
		{
			var triggerText = trimmed[(separatorIndex + 1)..].Trim();
			trimmed = trimmed[..separatorIndex].Trim();
			if (!Enum.TryParse(triggerText, ignoreCase: true, out trigger))
				return false;
		}

		return InputChord.TryParse(trimmed, out chord);
	}

	private sealed class Subscription(Action dispose) : IDisposable
	{
		private Action? _dispose = dispose;

		public void Dispose()
		{
			_dispose?.Invoke();
			_dispose = null;
		}
	}

	private sealed class KeyBindingDocument
	{
		public Dictionary<string, string[]> Bindings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
	}

	private sealed class TriggeredKeyComparer : IEqualityComparer<(string ActionId, InputTrigger Trigger)>
	{
		public static readonly TriggeredKeyComparer Instance = new();

		public bool Equals((string ActionId, InputTrigger Trigger) x, (string ActionId, InputTrigger Trigger) y)
			=> x.Trigger == y.Trigger && StringComparer.OrdinalIgnoreCase.Equals(x.ActionId, y.ActionId);

		public int GetHashCode((string ActionId, InputTrigger Trigger) obj)
			=> HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.ActionId), obj.Trigger);
	}
}
