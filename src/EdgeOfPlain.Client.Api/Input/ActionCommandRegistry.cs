using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Game.Commands;

namespace EdgeOfPlain.Client.Api.Input;

public delegate bool TryCreateActionCommand<TCommand>(GameActionContext context, out TCommand command)
	where TCommand : struct, INetworkCommand;

public readonly record struct ActionDefaultBinding(string ActionId, InputTrigger Trigger, InputChord Chord);

public readonly record struct ActionDefaultBindingChange(
	string ActionId,
	InputTrigger Trigger,
	InputChord? PreviousChord,
	InputChord? CurrentChord);

public sealed class ActionCommandRegistry
{
	private readonly Dictionary<BindingKey, ActionBinding> _handlers = new(BindingKeyComparer.Instance);

	public event Action<ActionDefaultBindingChange>? DefaultBindingChanged;

	public int Count => _handlers.Count;

	public IReadOnlyCollection<string> RegisteredActions
		=> _handlers.Keys
			.Select(static key => key.ActionId)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToArray();

	public void BindCommand<TCommand>(
		string actionId,
		TryCreateActionCommand<TCommand> factory,
		InputTrigger trigger = InputTrigger.Pressed,
		InputChord? defaultBinding = null)
		where TCommand : struct, INetworkCommand
	{
		ArgumentNullException.ThrowIfNull(factory);
		BindHandler(actionId, WrapTryCommand(factory), trigger, defaultBinding);
	}

	public void BindCommand<TCommand>(
		string actionId,
		TryCreateActionCommand<TCommand> factory,
		Key defaultKey,
		KeyModifiers defaultModifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		where TCommand : struct, INetworkCommand
		=> BindCommand(actionId, factory, trigger, InputChord.FromKey(defaultKey, defaultModifiers));

	public void BindCommand<TCommand>(
		string actionId,
		Func<GameActionContext, TCommand> factory,
		InputTrigger trigger = InputTrigger.Pressed,
		InputChord? defaultBinding = null)
		where TCommand : struct, INetworkCommand
	{
		ArgumentNullException.ThrowIfNull(factory);
		BindHandler(actionId, WrapCommand(factory), trigger, defaultBinding);
	}

	public void BindCommand<TCommand>(
		string actionId,
		Func<GameActionContext, TCommand> factory,
		Key defaultKey,
		KeyModifiers defaultModifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		where TCommand : struct, INetworkCommand
		=> BindCommand(actionId, factory, trigger, InputChord.FromKey(defaultKey, defaultModifiers));

	public void BindCommand<TCommand>(
		string actionId,
		Func<GameActionContext, TCommand?> factory,
		InputTrigger trigger = InputTrigger.Pressed,
		InputChord? defaultBinding = null)
		where TCommand : struct, INetworkCommand
	{
		ArgumentNullException.ThrowIfNull(factory);
		BindHandler(actionId, WrapNullableCommand(factory), trigger, defaultBinding);
	}

	public void BindCommand<TCommand>(
		string actionId,
		Func<GameActionContext, TCommand?> factory,
		Key defaultKey,
		KeyModifiers defaultModifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		where TCommand : struct, INetworkCommand
		=> BindCommand(actionId, factory, trigger, InputChord.FromKey(defaultKey, defaultModifiers));

	public void BindHandler(
		string actionId,
		Func<GameActionContext, bool> handler,
		InputTrigger trigger = InputTrigger.Pressed,
		InputChord? defaultBinding = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		ArgumentNullException.ThrowIfNull(handler);

		var key = new BindingKey(actionId, trigger);
		var previousDefault = _handlers.TryGetValue(key, out var previous) ? previous.DefaultBinding : null;
		_handlers[key] = new ActionBinding(handler, defaultBinding);

		if (previousDefault != defaultBinding)
			DefaultBindingChanged?.Invoke(new ActionDefaultBindingChange(actionId, trigger, previousDefault, defaultBinding));
	}

	public void BindHandler(
		string actionId,
		Func<GameActionContext, bool> handler,
		Key defaultKey,
		KeyModifiers defaultModifiers = KeyModifiers.None,
		InputTrigger trigger = InputTrigger.Pressed)
		=> BindHandler(actionId, handler, trigger, InputChord.FromKey(defaultKey, defaultModifiers));

	internal Action BindHandlerWithRollback(
		string actionId,
		Func<GameActionContext, bool> handler,
		InputTrigger trigger = InputTrigger.Pressed,
		InputChord? defaultBinding = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		ArgumentNullException.ThrowIfNull(handler);

		var key = new BindingKey(actionId, trigger);
		var hadPrevious = _handlers.TryGetValue(key, out var previous);
		var previousDefault = hadPrevious ? previous.DefaultBinding : null;
		_handlers[key] = new ActionBinding(handler, defaultBinding);

		if (previousDefault != defaultBinding)
			DefaultBindingChanged?.Invoke(new ActionDefaultBindingChange(actionId, trigger, previousDefault, defaultBinding));

		return () =>
		{
			if (!_handlers.TryGetValue(key, out var current) || !ReferenceEquals(current.Handler, handler))
				return;

			var currentDefault = current.DefaultBinding;
			InputChord? restoredDefault = null;

			if (hadPrevious)
			{
				_handlers[key] = previous;
				restoredDefault = previous.DefaultBinding;
			}
			else
			{
				_handlers.Remove(key);
			}

			if (currentDefault != restoredDefault)
				DefaultBindingChanged?.Invoke(new ActionDefaultBindingChange(actionId, trigger, currentDefault, restoredDefault));
		};
	}

	public bool Unbind(string actionId, InputTrigger? trigger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);

		if (trigger is { } specific)
			return RemoveKey(new BindingKey(actionId, specific));

		var removed = false;
		foreach (var candidate in Enum.GetValues<InputTrigger>())
			removed |= RemoveKey(new BindingKey(actionId, candidate));
		return removed;
	}

	public bool HasBinding(string actionId, InputTrigger? trigger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);

		if (trigger is { } specific)
			return TryResolve(actionId, specific, out _);

		foreach (var candidate in Enum.GetValues<InputTrigger>())
		{
			if (TryResolve(actionId, candidate, out _))
				return true;
		}

		return false;
	}

	public bool TryGetDefaultBinding(string actionId, InputTrigger trigger, out InputChord chord)
	{
		if (!string.IsNullOrWhiteSpace(actionId) &&
		    _handlers.TryGetValue(new BindingKey(actionId, trigger), out var binding) &&
		    binding.DefaultBinding is { } defaultChord)
		{
			chord = defaultChord;
			return true;
		}

		chord = default;
		return false;
	}

	public IReadOnlyList<ActionDefaultBinding> GetDefaultBindings()
	{
		var result = new List<ActionDefaultBinding>();
		foreach (var (key, binding) in _handlers)
		{
			if (binding.DefaultBinding is { } chord)
				result.Add(new ActionDefaultBinding(key.ActionId, key.Trigger, chord));
		}

		return result;
	}

	public bool TryResolve(
		string actionId,
		InputTrigger trigger,
		[NotNullWhen(true)] out Func<GameActionContext, bool>? handler)
	{
		if (string.IsNullOrWhiteSpace(actionId))
		{
			handler = null;
			return false;
		}

		if (_handlers.TryGetValue(new BindingKey(actionId, trigger), out var exact))
		{
			handler = exact.Handler;
			return true;
		}

		if (!actionId.Contains(':'))
		{
			var suffix = ":" + actionId;
			Func<GameActionContext, bool>? match = null;
			var ambiguous = false;

			foreach (var (candidateKey, candidateBinding) in _handlers)
			{
				if (candidateKey.Trigger != trigger) continue;
				if (!candidateKey.ActionId.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
				if (match is not null)
				{
					ambiguous = true;
					break;
				}

				match = candidateBinding.Handler;
			}

			if (!ambiguous && match is not null)
			{
				handler = match;
				return true;
			}
		}

		handler = null;
		return false;
	}

	public bool TryDispatch(GameActionContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		return TryResolve(context.ActionId, context.Trigger, out var handler) && handler(context);
	}

	public void Clear()
	{
		if (_handlers.Count == 0) return;

		var removedDefaults = new List<ActionDefaultBindingChange>();
		foreach (var (key, binding) in _handlers)
		{
			if (binding.DefaultBinding is { } chord)
				removedDefaults.Add(new ActionDefaultBindingChange(key.ActionId, key.Trigger, chord, null));
		}

		_handlers.Clear();

		for (var i = 0; i < removedDefaults.Count; i++)
			DefaultBindingChanged?.Invoke(removedDefaults[i]);
	}

	private bool RemoveKey(BindingKey key)
	{
		if (!_handlers.Remove(key, out var removed))
			return false;

		if (removed.DefaultBinding is { } chord)
			DefaultBindingChanged?.Invoke(new ActionDefaultBindingChange(key.ActionId, key.Trigger, chord, null));

		return true;
	}

	internal static Func<GameActionContext, bool> WrapTryCommand<TCommand>(TryCreateActionCommand<TCommand> factory)
		where TCommand : struct, INetworkCommand
		=> context =>
		{
			if (!factory(context, out var command)) return false;
			context.SubmitCommand(in command);
			return true;
		};

	internal static Func<GameActionContext, bool> WrapCommand<TCommand>(Func<GameActionContext, TCommand> factory)
		where TCommand : struct, INetworkCommand
		=> context =>
		{
			var command = factory(context);
			context.SubmitCommand(in command);
			return true;
		};

	internal static Func<GameActionContext, bool> WrapNullableCommand<TCommand>(Func<GameActionContext, TCommand?> factory)
		where TCommand : struct, INetworkCommand
		=> context =>
		{
			if (factory(context) is not { } command) return false;
			context.SubmitCommand(in command);
			return true;
		};

	private readonly record struct ActionBinding(Func<GameActionContext, bool> Handler, InputChord? DefaultBinding);

	private readonly record struct BindingKey(string ActionId, InputTrigger Trigger);

	private sealed class BindingKeyComparer : IEqualityComparer<BindingKey>
	{
		public static readonly BindingKeyComparer Instance = new();

		public bool Equals(BindingKey x, BindingKey y)
			=> x.Trigger == y.Trigger && StringComparer.OrdinalIgnoreCase.Equals(x.ActionId, y.ActionId);

		public int GetHashCode(BindingKey obj)
			=> HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.ActionId), obj.Trigger);
	}
}
