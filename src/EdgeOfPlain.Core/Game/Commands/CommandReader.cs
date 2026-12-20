using System;
using System.IO;
using System.Text;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Commands;

public sealed class CommandReader : IDisposable
{
	private readonly MemoryStream _stream;
	private readonly BinaryReader _reader;

	public CommandReader(byte[] data, ContentStore? content = null)
		: this(data, 0, data.Length, content)
	{
	}

	public CommandReader(byte[] data, int offset, int count, ContentStore? content = null)
	{
		ArgumentNullException.ThrowIfNull(data);
		_stream = new MemoryStream(data, offset, count, writable: false);
		_reader = new BinaryReader(_stream, Encoding.UTF8, leaveOpen: true);
		Content = content;
	}

	public ContentStore Content => field ?? throw new InvalidOperationException(
		"CommandReader was created without a ContentStore and cannot resolve content references.");

	public int RemainingBytes => (int)(_stream.Length - _stream.Position);

	public byte ReadByte() => _reader.ReadByte();

	public int ReadInt32() => _reader.ReadInt32();

	public ushort ReadUInt16() => _reader.ReadUInt16();

	public long ReadInt64() => _reader.ReadInt64();

	public bool ReadBoolean() => _reader.ReadBoolean();

	public string ReadString() => _reader.ReadString();

	public byte[] ReadBytes()
	{
		var length = _reader.ReadInt32();
		if (length < 0 || length > RemainingBytes)
			throw new InvalidDataException("Invalid byte array length in command payload.");
		return _reader.ReadBytes(length);
	}

	public byte[] ReadRemainingBytes() => _reader.ReadBytes(RemainingBytes);

	public Fixed64 ReadFixed() => Fixed64.FromRaw(_reader.ReadInt64());

	public TEnum ReadEnum<TEnum>() where TEnum : struct, Enum
	{
		var underlying = Type.GetTypeCode(Enum.GetUnderlyingType(typeof(TEnum)));
		object raw = underlying switch
		{
			TypeCode.SByte => (sbyte)_reader.ReadByte(),
			TypeCode.Byte => _reader.ReadByte(),
			TypeCode.Int16 => (short)_reader.ReadUInt16(),
			TypeCode.UInt16 => _reader.ReadUInt16(),
			TypeCode.Int32 => _reader.ReadInt32(),
			TypeCode.UInt32 => (uint)_reader.ReadInt32(),
			TypeCode.Int64 => _reader.ReadInt64(),
			TypeCode.UInt64 => (ulong)_reader.ReadInt64(),
			_ => throw new NotSupportedException($"Unsupported enum underlying type for '{typeof(TEnum).FullName}'."),
		};
		return (TEnum)Enum.ToObject(typeof(TEnum), raw);
	}

	public WorldKey ReadWorldKey() => new(_reader.ReadInt32());

	public UnitId ReadUnitId() => new(_reader.ReadInt32());

	public void Dispose()
	{
		_reader.Dispose();
		_stream.Dispose();
	}
}
