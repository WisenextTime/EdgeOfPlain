using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Definitions.Turrets;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using Tomlyn;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Utils;

public static class TomlynUtils
{
	private static readonly Lock _gate = new();
	private static readonly List<TomlConverter> _converters = [];
	private static TomlSerializerOptions _options = CreateOptions();
	private static int _contentVersion = ContentTypeRegistry.Version;
	private static int _schemaVersion = MapSchemaRegistry.Version;

	public static TomlSerializerOptions Options
	{
		get
		{
			var contentVersion = ContentTypeRegistry.Version;
			var schemaVersion = MapSchemaRegistry.Version;
			if (contentVersion == Volatile.Read(ref _contentVersion) &&
			    schemaVersion == Volatile.Read(ref _schemaVersion))
				return Volatile.Read(ref _options);

			lock (_gate)
			{
				if (ContentTypeRegistry.Version != _contentVersion ||
				    MapSchemaRegistry.Version != _schemaVersion)
					RebuildLocked();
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
		_schemaVersion = MapSchemaRegistry.Version;
	}

	private static TomlSerializerOptions CreateOptions()
	{
		var mappings = new Dictionary<Type, IReadOnlyList<TomlDerivedType>>
		{
			[typeof(ContentDef)] = ContentTypeRegistry.BuildDerivedTypes<ContentDef>(),
			[typeof(TraitDef)] = ContentTypeRegistry.BuildDerivedTypes<TraitDef>(),
			[typeof(ProjectileDeliveryDef)] = ContentTypeRegistry.BuildDerivedTypes<ProjectileDeliveryDef>(),
			[typeof(ProjectileTraitDef)] = ContentTypeRegistry.BuildDerivedTypes<ProjectileTraitDef>(),
			[typeof(RegionShapeDef)] = MapSchemaRegistry.BuildDerivedTypes<RegionShapeDef>(),
			[typeof(TriggerEventDef)] = MapSchemaRegistry.BuildDerivedTypes<TriggerEventDef>(),
			[typeof(TriggerConditionDef)] = MapSchemaRegistry.BuildDerivedTypes<TriggerConditionDef>(),
			[typeof(TriggerActionDef)] = MapSchemaRegistry.BuildDerivedTypes<TriggerActionDef>(),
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
