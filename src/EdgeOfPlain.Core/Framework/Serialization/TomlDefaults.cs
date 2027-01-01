using System.Text.Json;
using EdgeOfPlain.Core.Framework.Graphics;
using Tomlyn;

namespace EdgeOfPlain.Core.Framework.Serialization;

/// <summary>
/// Shared TOML serializer options for flat configuration formats that stay on TOML
/// (manifests, texture atlases, UI themes, and key bindings).
/// </summary>
public static class TomlDefaults
{
	public static TomlSerializerOptions Options { get; } = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		Converters =
		[
			new NineSliceSerializer(),
			new ColorFSerializer(),
		],
	};
}
