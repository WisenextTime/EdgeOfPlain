using System;
using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Worlds;
using LiteNetLib.Utils;

namespace EdgeOfPlain.Net;

public sealed class NetworkCommandInput
{
	private readonly CommandRegistry _commands;
	private readonly List<ICommand> _commandsBuffer = [];

	public NetworkCommandInput(GameContent content)
		: this((content ?? throw new ArgumentNullException(nameof(content))).Commands)
	{
	}

	public NetworkCommandInput(CommandRegistry commands)
	{
		_commands = commands ?? throw new ArgumentNullException(nameof(commands));
	}

	public int Count => _commandsBuffer.Count;

	public void Clear() => _commandsBuffer.Clear();

	public void Add<TCommand>(in TCommand command) where TCommand : struct, INetworkCommand
	{
		_commands.FindNetwork(typeof(TCommand));
		_commandsBuffer.Add(command);
	}

	public byte[] Flush(int maxPayloadBytes = BattleRoomOptions.DefaultMaxPayloadBytes)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(maxPayloadBytes, sizeof(ushort));
		if (_commandsBuffer.Count > ushort.MaxValue) throw new InvalidOperationException("Too many network commands in one frame.");
		var writer = new NetDataWriter();
		writer.Put((ushort)_commandsBuffer.Count);
		foreach (var command in _commandsBuffer)
		{
			var entry = _commands.FindNetwork(command.GetType());
			using var data = new CommandWriter();
			entry.Write(data, command);
			var commandBytes = data.ToArray();
			if (commandBytes.Length > ushort.MaxValue) throw new InvalidOperationException("Network command is too large.");
			writer.Put(entry.Id);
			writer.Put((ushort)commandBytes.Length);
			writer.Put(commandBytes, 0, commandBytes.Length);
		}
		if (writer.Length > maxPayloadBytes) throw new InvalidOperationException("Command input exceeds the network frame limit.");
		_commandsBuffer.Clear();
		var result = new byte[writer.Length];
		Array.Copy(writer.Data, result, result.Length);
		return result;
	}
}

public static class NetworkCommands
{
	public static void Enqueue(TurnFrame frame, ICommandSink sink, GameContent content)
	{
		ArgumentNullException.ThrowIfNull(sink);
		ArgumentNullException.ThrowIfNull(content);
		var batch = new CommandBatch();
		foreach (var player in frame.Players)
			Decode(player.Payload, batch, content, player.PlayerId);
		batch.Apply(sink);
	}

	public static void Validate(byte[] payload, GameContent content)
	{
		ArgumentNullException.ThrowIfNull(content);
		Decode(payload, new CommandBatch(), content);
	}

	private static void Decode(byte[] payload, CommandBatch batch, GameContent content, int playerId = 0)
	{
		batch.PlayerId = playerId;
		try
		{
			var reader = new NetDataReader(payload);
			if (reader.AvailableBytes < sizeof(ushort)) throw new InvalidOperationException("Truncated command frame.");
			var count = reader.GetUShort();
			for (var i = 0; i < count; i++)
			{
				if (reader.AvailableBytes < 2 * sizeof(ushort)) throw new InvalidOperationException("Truncated command entry.");
				var entry = content.Commands.FindNetwork(reader.GetUShort());
				var length = reader.GetUShort();
				if (reader.AvailableBytes < length) throw new InvalidOperationException("Truncated command payload.");
				var bytes = new byte[length];
				reader.GetBytes(bytes, 0, length);
				using var commandReader = new CommandReader(bytes, content.Store);
				entry.Read(commandReader, batch);
				if (commandReader.RemainingBytes != 0) throw new InvalidOperationException("Command payload has trailing data.");
			}
			if (reader.AvailableBytes != 0) throw new InvalidOperationException("Command frame has trailing data.");
		}
		catch(Exception exception) when(exception is not OutOfMemoryException)
		{
			throw new InvalidDataException("Invalid network command payload.", exception);
		}
	}

	private sealed class CommandBatch : ICommandSink
	{
		private readonly List<IPendingCommand> _pending = [];

		public int PlayerId { get; set; }

		public void Enqueue<TCommand>(in TCommand command) where TCommand : struct, ICommand
		{
			var value = command;
			if (value is IPlayerCommand player)
			{
				player.PlayerId = PlayerId;
				value = (TCommand)player;
			}
			_pending.Add(new PendingCommand<TCommand>(value));
		}

		public void Apply(ICommandSink sink)
		{
			if (sink is GameCore core)
				foreach (var pending in _pending)
					core.ValidateDestination(pending.Value);
			foreach (var pending in _pending) pending.Apply(sink);
		}
	}

	private interface IPendingCommand
	{
		ICommand Value { get; }
		void Apply(ICommandSink sink);
	}

	private sealed record PendingCommand<TCommand>(TCommand Command) : IPendingCommand
		where TCommand : struct, ICommand
	{
		public ICommand Value => Command;
		public void Apply(ICommandSink sink) => sink.Enqueue(Command);
	}
}