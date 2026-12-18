using FixedMathSharp;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Framework.Serialization;

public sealed class Vector2DConverter : TomlConverter<Vector2d>
{
	private static readonly Fixed64Converter _componentConverter = new();

	public override Vector2d Read(TomlReader reader)
	{
		if (reader.TokenType != TomlTokenType.StartArray)
			throw reader.CreateException("Expected a TOML array [x, y] for Vector2d.");

		reader.Read();
		var x = ReadComponent(reader);
		reader.Read();
		var y = ReadComponent(reader);
		reader.Read();

		if (reader.TokenType != TomlTokenType.EndArray)
			throw reader.CreateException("Expected exactly two numbers [x, y] for Vector2d.");

		reader.Read();
		return new Vector2d(x, y);
	}

	public override void Write(TomlWriter writer, Vector2d value)
	{
		writer.WriteStartArray();
		_componentConverter.Write(writer, value.X);
		_componentConverter.Write(writer, value.Y);
		writer.WriteEndArray();
	}

	private static Fixed64 ReadComponent(TomlReader reader)
	{
		if (reader.TokenType is not (TomlTokenType.Integer or TomlTokenType.Float))
			throw reader.CreateException("Vector2d components must be numbers.");

		return _componentConverter.Read(reader);
	}
}
