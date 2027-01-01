using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Framework.Serialization;

namespace EdgeOfPlain.Core.Game.Maps;

public struct Map(int width, int height)
{
	public const ushort EmptyGid = 0;
	[JsonIgnore]
	public static Version DefaultMapVersion => new(1, 0, 0);

	[JsonConstructor]
	public Map() : this(0, 0) { }

	public Version MapVersion { get; set; } = DefaultMapVersion;
	[JsonConverter(typeof(TileGridConverter))]
	public ushort[,] Tiles { get; set; } = new ushort[width, height];
	public List<TileSetData> Tilesets { get; set; } = [];
	public List<RegionDef> Regions { get; set; } = [];
	public List<TriggerDef> Triggers { get; set; } = [];
	public List<VariableDef> Variables { get; set; } = [];
	public int Width => Tiles.GetLength(0);
	public int Height => Tiles.GetLength(1);
}

public struct TileSetData()
{
	public string TileSet { get; set; } = string.Empty;
	public ushort FirstGid { get; set; }
}

public sealed class TileGridConverter : JsonConverter<ushort[,]>, IJsonSchemaProvider
{
	public override ushort[,] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.String)
			throw new JsonException($"Expected a base64 string for tile grid, got {reader.TokenType}.");

		var source = reader.GetString() ?? throw new JsonException("Tile grid payload cannot be null.");
		var decompressed = Decompress(source);

		if (decompressed.Length < 2 * sizeof(int))
			throw new InvalidDataException($"Tile grid payload is truncated: {decompressed.Length} byte");

		var rows = BinaryPrimitives.ReadInt32LittleEndian(decompressed.AsSpan(0));
		var cols = BinaryPrimitives.ReadInt32LittleEndian(decompressed.AsSpan(4));

		if (rows < 0 || cols < 0)
			throw new InvalidDataException($"Tile grid has a negative size ({rows}x{cols})");

		var length = (long)rows * cols * sizeof(ushort);
		if (length + 2 * sizeof(int) > decompressed.Length)
			throw new InvalidDataException(
				$"Tile grid payload is truncated: {rows}x{cols} needs {length} byte" +
				$" but only {decompressed.Length - 2 * sizeof(int)} byte remained");

		var value = new ushort[rows, cols];
		Buffer.BlockCopy(decompressed, 8, value, 0, (int)length);
		return value;
	}

	public override void Write(Utf8JsonWriter writer, ushort[,] value, JsonSerializerOptions options)
	{
		var rows = value.GetLength(0);
		var cols = value.GetLength(1);
		var length = (long)rows * cols * sizeof(ushort);

		if (length + 2 * sizeof(int) > int.MaxValue)
			throw new InvalidOperationException($"Tile grid {rows}x{cols} is too large to serialize");

		var raw = new byte[length + 2 * sizeof(int)];
		BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(0), rows);
		BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(4), cols);
		Buffer.BlockCopy(value, 0, raw, 8, (int)length);
		var compressed = Compress(raw);
		writer.WriteStringValue(compressed);
	}

	public JsonObject CreateSchema(Type targetType) => new()
	{
		["type"] = "string",
		["contentEncoding"] = "base64",
	};

	private static string Compress(byte[] data)
	{
		using var output = new MemoryStream();
		using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize, true))
			deflate.Write(data, 0, data.Length);
		return Convert.ToBase64String(output.ToArray());
	}

	private static byte[] Decompress(string data)
	{
		using var input = new MemoryStream(Convert.FromBase64String(data));
		using var deflate = new DeflateStream(input, CompressionMode.Decompress);
		using var output = new MemoryStream();
		deflate.CopyTo(output);
		return output.ToArray();
	}
}
