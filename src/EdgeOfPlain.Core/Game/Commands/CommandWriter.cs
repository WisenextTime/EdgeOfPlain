using System;
using System.IO;
using System.Text;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Commands;

public sealed class CommandWriter : IDisposable
{
	private readonly MemoryStream _stream;
	private readonly BinaryWriter _writer;

	public CommandWriter()
	{
		_stream = new MemoryStream();
		_writer = new BinaryWriter(_stream, Encoding.UTF8, leaveOpen: true);
	}

	public int Length => (int)_stream.Length;

	public void WriteByte(byte value) => _writer.Write(value);

	public void WriteInt32(int value) => _writer.Write(value);

	public void WriteUInt16(ushort value) => _writer.Write(value);

	public void WriteInt64(long value) => _writer.Write(value);

	public void WriteBoolean(bool value) => _writer.Write(value);

	public void WriteString(string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		_writer.Write(value);
	}

	public void WriteBytes(ReadOnlySpan<byte> bytes)
	{
		_writer.Write(bytes.Length);
		_writer.Write(bytes);
	}

	public void WriteRawBytes(ReadOnlySpan<byte> bytes) => _writer.Write(bytes);

	public void WriteFixed(Fixed64 value) => _writer.Write(value.m_rawValue);

	public void WriteEnum<TEnum>(TEnum value) where TEnum : struct, Enum
	{
		var underlying = Type.GetTypeCode(Enum.GetUnderlyingType(typeof(TEnum)));
		switch (underlying)
		{
			case TypeCode.SByte:
			case TypeCode.Byte:
				_writer.Write(Convert.ToByte(value));
				break;
			case TypeCode.Int16:
			case TypeCode.UInt16:
				_writer.Write(Convert.ToUInt16(value));
				break;
			case TypeCode.Int32:
			case TypeCode.UInt32:
				_writer.Write(Convert.ToInt32(value));
				break;
			case TypeCode.Int64:
			case TypeCode.UInt64:
				_writer.Write(Convert.ToInt64(value));
				break;
			default:
				throw new NotSupportedException($"Unsupported enum underlying type for '{typeof(TEnum).FullName}'.");
		}
	}

	public void WriteWorldKey(WorldKey key) => _writer.Write(key.Value);

	public void WriteUnitId(UnitId id) => _writer.Write(id.Value);

	public byte[] ToArray()
	{
		_writer.Flush();
		return _stream.ToArray();
	}

	public void Dispose()
	{
		_writer.Dispose();
		_stream.Dispose();
	}
}
