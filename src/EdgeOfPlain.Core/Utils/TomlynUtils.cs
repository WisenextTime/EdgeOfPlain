using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;
using System.Linq;
using Tomlyn;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Utils;

public static class TomlynUtils
{
	private static readonly Lock _gate = new();
	private static readonly List<TomlConverter> _converters = [];
	private static TomlSerializerOptions _options = CreateOptions();
	private static int _contentVersion = ContentTypeRegistry.Version;

	public static TomlSerializerOptions Options
	{
		get
		{
			var version = ContentTypeRegistry.Version;
			if (version == Volatile.Read(ref _contentVersion))
				return Volatile.Read(ref _options);

			lock (_gate)
			{
				if (version != _contentVersion) RebuildLocked();
				return _options;
			}
		}
	}

	public static void RegisterConverter(TomlConverter converter)
	{
		ArgumentNullException.ThrowIfNull(converter);

		lock (_gate)
		{
			_converters.Add(converter);
			RebuildLocked();
		}
	}

	public static void RegisterConverter<TConverter>() where TConverter : TomlConverter, new()
		=> RegisterConverter(new TConverter());

	public static void Refresh()
	{
		lock (_gate) RebuildLocked();
	}

	private static void RebuildLocked()
	{
		_options = CreateOptions();
		_contentVersion = ContentTypeRegistry.Version;
	}

	private static TomlSerializerOptions CreateOptions()
	{
		var mappings = new Dictionary<Type, IReadOnlyList<TomlDerivedType>>
		{
			[typeof(ContentDef)] = ContentTypeRegistry.BuildDerivedTypes<ContentDef>(),
			[typeof(TraitDef)] = ContentTypeRegistry.BuildDerivedTypes<TraitDef>(),
		};

		return new TomlSerializerOptions
		{
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			PropertyNameCaseInsensitive = true,
			PolymorphismOptions = new TomlPolymorphismOptions
			{
				TypeDiscriminatorPropertyName = "type",
				DerivedTypeMappings = mappings,
			},
			Converters = [.. _converters],
		};
	}
}
