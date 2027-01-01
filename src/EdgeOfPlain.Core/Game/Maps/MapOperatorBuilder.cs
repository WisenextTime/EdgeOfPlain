using System;
using System.IO;
using System.Text.Json;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Framework.Serialization;

namespace EdgeOfPlain.Core.Game.Maps;

public static class MapOperatorBuilder
{
	public static ResourceOperator<Map> Create(SchemaRegistry schema)
	{
		ArgumentNullException.ThrowIfNull(schema);
		return new ResourceOperator<Map>(stream =>
		{
			using var reader = new StreamReader(stream);
			return JsonSerializer.Deserialize<Map>(reader.ReadToEnd(), schema.Options);
		});
	}
}
