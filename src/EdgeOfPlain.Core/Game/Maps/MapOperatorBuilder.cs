using System;
using System.IO;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Framework.Serialization;
using Tomlyn;

namespace EdgeOfPlain.Core.Game.Maps;

public static class MapOperatorBuilder
{
	private static readonly Func<Stream, Map> _loader = stream =>
	{
		using var reader = new StreamReader(stream);
		return TomlSerializer.Deserialize<Map>(reader.ReadToEnd(), TomlynUtils.Options);
	};

	public static ResourceOperator<Map> Build => field ??= new ResourceOperator<Map>(_loader);
}
