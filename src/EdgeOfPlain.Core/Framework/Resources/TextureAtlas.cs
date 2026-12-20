using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Core.Framework.Serialization;
using Tomlyn;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Framework.Resources;

public sealed class TextureAtlas
{
	[TomlPropertyName("pages")]
	public List<string> Pages { get; set; } = [];

	[TomlRequired]
	[TomlPropertyName("sprite")]
	public List<SpriteData> Sprites { get; set; } = [];

	public static TextureAtlas Parse(string toml, TomlSerializerOptions? options = null)
		=> TomlSerializer.Deserialize<TextureAtlas>(toml, options ?? SchemaRegistry.DefaultOptions)
		   ?? throw new InvalidDataException("the atlas does not describe any sprite");

	public struct SpriteData
	{
		[TomlRequired]
		public string Id { get; set; }
		[TomlRequired]
		public int X { get; set; }
		[TomlRequired]
		public int Y { get; set; }
		[TomlRequired]
		public int Width { get; set; }
		[TomlRequired]
		public int Height { get; set; }
		[TomlPropertyName("page")]
		public int Page { get; set; }
	}
}