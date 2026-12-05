using System;
using System.IO;
using EdgeOfPlain.Core.Definitions.Worlds;
using EdgeOfPlain.Core.Utils;
using Tomlyn;

namespace EdgeOfPlain.Core.Framework.Resource;

public static class TextOperatorBuilder
{
	private static readonly Func<Stream, string> _loader = stream =>
	{
		using var reader = new StreamReader(stream);
		return reader.ReadToEnd();
	};
	private static readonly Action<Stream, string> _saver = (stream, text) =>
	{
		using var writer = new StreamWriter(stream);
		writer.Write(text);
	};
	public static ResourceOperator<string> Build => field ??= new ResourceOperator<string>(_loader, _saver);
}

public static class BufferOperatorBuilder
{
	private static readonly Func<Stream, byte[]> _loader = stream =>
	{
		var buffer = new byte[stream.Length];
		var span = new Span<byte>(buffer);
		stream.ReadExactly(span);
		return  buffer;
	};
	private static readonly Action<Stream, byte[]> _saver = (stream, buffer) =>
	{
		stream.Write(buffer, 0, buffer.Length);
	};
	public static ResourceOperator<byte[]> Build => field ??= new ResourceOperator<byte[]>(_loader, _saver);
}

public static class TextureAtlasOperatorBuilder
{
	private static readonly Func<Stream, TextureAtlas> _loader = stream =>
	{
		using var reader = new StreamReader(stream);
		return TextureAtlas.Parse(reader.ReadToEnd());
	};

	public static ResourceOperator<TextureAtlas> Build => field ??= new ResourceOperator<TextureAtlas>(_loader);
}

public static class MapOperatorBuilder
{
	private static readonly Func<Stream, Map> _loader = stream =>
	{
		using var reader = new StreamReader(stream);
		return TomlSerializer.Deserialize<Map>(reader.ReadToEnd(), TomlynUtils.Options);
	};

	public static ResourceOperator<Map> Build => field ??= new ResourceOperator<Map>(_loader);
}