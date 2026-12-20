using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Core.Game.Commands;

internal interface ICommandApplierEntry
{
	Type CommandType { get; }

	void Apply(GameWorld world, CommandBus bus);
}

internal sealed class CommandApplierEntry<TCommand>(ICommandApplier<TCommand> applier) : ICommandApplierEntry
	where TCommand : struct, ICommand
{
	public Type CommandType => typeof(TCommand);

	public void Apply(GameWorld world, CommandBus bus)
	{
		var pending = bus.Pending<TCommand>();
		var count = pending.Count;

		for (var i = 0; i < count; i++)
		{
			var command = pending[i];
			applier.Apply(world, in command);
		}

		bus.Clear<TCommand>(count);
	}
}

internal interface ICoreCommandApplierEntry
{
	Type CommandType { get; }

	void Apply(GameCore core, CommandBus bus);
}

internal sealed class CoreCommandApplierEntry<TCommand>(ICoreCommandApplier<TCommand> applier) : ICoreCommandApplierEntry
	where TCommand : struct, ICommand
{
	public Type CommandType => typeof(TCommand);

	public void Apply(GameCore core, CommandBus bus)
	{
		var pending = bus.Pending<TCommand>();
		var count = pending.Count;

		for (var i = 0; i < count; i++)
		{
			var command = pending[i];
			applier.Apply(core, in command);
		}

		bus.Clear<TCommand>(count);
	}
}

public interface INetCommandEntry
{
	Type CommandType { get; }
	string Signature { get; }
	ushort Id { get; set; }
	void Write(CommandWriter writer, ICommand command);
	void Read(CommandReader reader, ICommandSink sink);
}

internal sealed class NetCommandEntry<TCommand> : INetCommandEntry where TCommand : struct, ICommand
{
	public Type CommandType => typeof(TCommand);
	public string Signature => $"{typeof(TCommand).Assembly.GetName().Name}:{typeof(TCommand).FullName}";
	public ushort Id { get; set; }

	public void Write(CommandWriter writer, ICommand command)
		=> ((INetworkCommand)(TCommand)command).Serialize(writer);

	public void Read(CommandReader reader, ICommandSink sink)
	{
		INetworkCommand command = (INetworkCommand)default(TCommand);
		command.Deserialize(reader);
		sink.Enqueue((TCommand)command);
	}
}

public sealed class CommandRegistry
{
	private readonly List<ICommandApplierEntry> _appliers = [];
	private readonly Dictionary<Type, ICommandApplierEntry> _applierByType = [];
	private readonly List<ICoreCommandApplierEntry> _coreAppliers = [];
	private readonly Dictionary<Type, ICoreCommandApplierEntry> _coreApplierByType = [];
	private readonly Dictionary<Type, INetCommandEntry> _networkByType = [];
	private readonly List<INetCommandEntry> _networkById = [];

	public bool IsSealed { get; private set; }

	public int ApplierCount => _appliers.Count;

	public int CoreApplierCount => _coreAppliers.Count;

	public IReadOnlyList<string> NetworkSignatures => _networkById.ConvertAll(entry => entry.Signature);

	internal IReadOnlyList<ICommandApplierEntry> Appliers => _appliers;

	public void RegisterApplier<TCommand>(ICommandApplier<TCommand> applier)
		where TCommand : struct, ICommand
	{
		ArgumentNullException.ThrowIfNull(applier);
		ThrowIfSealed();

		var commandType = typeof(TCommand);
		object? registered = (object?)_applierByType.GetValueOrDefault(commandType) ??
		                     _coreApplierByType.GetValueOrDefault(commandType);
		if (registered is not null)
			throw new InvalidOperationException(
				$"An applier for command '{commandType.FullName}' is already registered by '{registered.GetType().FullName}'.");

		var entry = new CommandApplierEntry<TCommand>(applier);
		_applierByType.Add(commandType, entry);
		_appliers.Add(entry);
		if (typeof(INetworkCommand).IsAssignableFrom(commandType))
			_networkByType.Add(commandType, new NetCommandEntry<TCommand>());
	}

	public void RegisterCoreApplier<TCommand>(ICoreCommandApplier<TCommand> applier)
		where TCommand : struct, ICommand
	{
		ArgumentNullException.ThrowIfNull(applier);
		ThrowIfSealed();

		var commandType = typeof(TCommand);
		object? registered = (object?)_applierByType.GetValueOrDefault(commandType) ??
		                     _coreApplierByType.GetValueOrDefault(commandType);
		if (registered is not null)
			throw new InvalidOperationException(
				$"An applier for command '{commandType.FullName}' is already registered by '{registered.GetType().FullName}'.");

		var entry = new CoreCommandApplierEntry<TCommand>(applier);
		_coreApplierByType.Add(commandType, entry);
		_coreAppliers.Add(entry);
		if (typeof(INetworkCommand).IsAssignableFrom(commandType))
			_networkByType.Add(commandType, new NetCommandEntry<TCommand>());
	}

	internal bool TryUnregisterApplier(Type commandType)
	{
		ArgumentNullException.ThrowIfNull(commandType);
		ThrowIfSealed();

		if (!_applierByType.Remove(commandType, out var entry)) return false;

		_appliers.Remove(entry);
		_networkByType.Remove(commandType);
		return true;
	}

	internal bool TryUnregisterCoreApplier(Type commandType)
	{
		ArgumentNullException.ThrowIfNull(commandType);
		ThrowIfSealed();

		if (!_coreApplierByType.Remove(commandType, out var entry)) return false;

		_coreAppliers.Remove(entry);
		_networkByType.Remove(commandType);
		return true;
	}

	internal ICommandApplierEntry? FindApplier(Type commandType)
		=> _applierByType.GetValueOrDefault(commandType);

	internal ICoreCommandApplierEntry? FindCoreApplier(Type commandType)
		=> _coreApplierByType.GetValueOrDefault(commandType);

	public void Seal()
	{
		if (IsSealed) return;

		_networkById.AddRange(_networkByType.Values);
		_networkById.Sort(static (a, b) => string.Compare(a.Signature, b.Signature, StringComparison.Ordinal));
		if (_networkById.Count > ushort.MaxValue)
			throw new InvalidOperationException("Too many network command types.");
		for (var i = 0; i < _networkById.Count; i++)
		{
			if (i > 0 && _networkById[i].Signature == _networkById[i - 1].Signature)
				throw new InvalidOperationException($"Duplicate network command signature '{_networkById[i].Signature}'.");
			_networkById[i].Id = (ushort)i;
		}
		IsSealed = true;
	}

	public INetCommandEntry FindNetwork(Type type)
	{
		if (!IsSealed) throw new InvalidOperationException("Command registry is not sealed.");
		return _networkByType.TryGetValue(type, out var entry)
			? entry
			: throw new InvalidOperationException($"Command '{type.FullName}' is not registered for networking.");
	}

	public INetCommandEntry FindNetwork(ushort id)
	{
		if (!IsSealed || id >= _networkById.Count)
			throw new InvalidOperationException($"Unknown network command ID {id}.");
		return _networkById[id];
	}

	private void ThrowIfSealed()
	{
		if (IsSealed) throw new InvalidOperationException("Command registry is already sealed.");
	}
}
