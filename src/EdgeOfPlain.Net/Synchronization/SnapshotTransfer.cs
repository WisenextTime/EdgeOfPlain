using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using LiteNetLib.Utils;

namespace EdgeOfPlain.Net.Synchronization;

internal static class SynchronizationProtocol
{
	public const int ChunkBytes = 48 * 1024;
	public const int ChunksPerPoll = 4;

	public static NetDataWriter Control(TurnMessage message, long id)
	{
		var writer = TurnProtocol.Create(message);
		writer.Put(id);
		return writer;
	}

	public static long ReadId(NetDataReader reader)
	{
		TurnProtocol.Require(reader.AvailableBytes >= sizeof(long));
		return reader.GetLong();
	}

	public static void Observe(Task? task)
	{
		if (task is null) return;
		_ = task.ContinueWith(static failed => _ = failed.Exception, CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
	}
}

internal sealed class SnapshotTransmission(long id, byte[] bytes, byte[] hash)
{
	private int _offset;

	public static SnapshotTransmission Create(
		long id,
		byte[] bytes,
		int maxSnapshotBytes = BattleRoomOptions.DefaultMaxSnapshotBytes)
	{
		ArgumentNullException.ThrowIfNull(bytes);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxSnapshotBytes, 1);
		TurnProtocol.Require(bytes.Length > 0 && bytes.Length <= maxSnapshotBytes);
		return new(id, bytes, SHA256.HashData(bytes));
	}

	public NetDataWriter Begin()
	{
		var writer = SynchronizationProtocol.Control(TurnMessage.SnapshotBegin, id);
		writer.Put(bytes.Length);
		writer.Put(hash);
		return writer;
	}

	public bool SendChunks(Action<NetDataWriter> send)
	{
		for (var i = 0; i < SynchronizationProtocol.ChunksPerPoll && _offset < bytes.Length; i++)
		{
			var count = Math.Min(SynchronizationProtocol.ChunkBytes, bytes.Length - _offset);
			var writer = SynchronizationProtocol.Control(TurnMessage.SnapshotChunk, id);
			writer.Put(_offset);
			TurnProtocol.WritePayload(writer, bytes.AsSpan(_offset, count));
			send(writer);
			_offset += count;
		}
		return _offset == bytes.Length;
	}
}

internal sealed class SnapshotReception
{
	private readonly byte[] _bytes;
	private readonly byte[] _hash;
	private readonly int _maxChunks;
	private int _received;
	private int _chunksReceived;

	public SnapshotReception(NetDataReader reader, int maxSnapshotBytes = BattleRoomOptions.DefaultMaxSnapshotBytes)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(maxSnapshotBytes, 1);
		TurnProtocol.Require(reader.AvailableBytes == sizeof(int) + SHA256.HashSizeInBytes);
		var length = reader.GetInt();
		TurnProtocol.Require(length > 0 && length <= maxSnapshotBytes);
		_hash = new byte[SHA256.HashSizeInBytes];
		reader.GetBytes(_hash, 0, _hash.Length);
		_bytes = new byte[length];
		_maxChunks = (int)(((long)length + SynchronizationProtocol.ChunkBytes - 1) / SynchronizationProtocol.ChunkBytes);
	}

	public bool Append(NetDataReader reader)
	{
		TurnProtocol.Require(reader.AvailableBytes >= sizeof(int));
		var offset = reader.GetInt();
		var chunk = TurnProtocol.ReadPayload(reader, SynchronizationProtocol.ChunkBytes);
		TurnProtocol.RequireEnd(reader);
		TurnProtocol.Require(offset == _received && chunk.Length > 0 && chunk.Length <= _bytes.Length - _received);
		TurnProtocol.Require(_chunksReceived < _maxChunks);
		chunk.CopyTo(_bytes, _received);
		_received += chunk.Length;
		_chunksReceived++;
		return _received == _bytes.Length;
	}

	public Task<byte[]> CompleteAsync(CancellationToken cancellationToken)
	{
		TurnProtocol.Require(_received == _bytes.Length);
		return Task.Run(() =>
		{
			cancellationToken.ThrowIfCancellationRequested();
			TurnProtocol.Require(CryptographicOperations.FixedTimeEquals(SHA256.HashData(_bytes), _hash));
			return _bytes;
		}, cancellationToken);
	}
}