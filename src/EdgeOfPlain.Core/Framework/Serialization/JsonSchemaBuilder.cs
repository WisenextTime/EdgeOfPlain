using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;

namespace EdgeOfPlain.Core.Framework.Serialization;

public static class JsonSchemaBuilder
{
	public const string Draft202012 = "https://json-schema.org/draft/2020-12/schema";

	public static JsonObject Export(
		JsonSerializerOptions options,
		Type rootType,
		IReadOnlyList<JsonConverter> converters,
		string? title = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(rootType);
		ArgumentNullException.ThrowIfNull(converters);

		var converterSchemas = new Dictionary<Type, IJsonSchemaProvider>();
		foreach (var converter in converters)
		{
			if (converter is not IJsonSchemaProvider provider) continue;

			var targetType = FindConverterTargetType(converter.GetType());
			if (targetType is not null)
				converterSchemas[targetType] = provider;
		}

		var exporterOptions = new JsonSchemaExporterOptions
		{
			TreatNullObliviousAsNonNullable = true,
			TransformSchemaNode = (context, schema) =>
			{
				var effectiveType = Nullable.GetUnderlyingType(context.TypeInfo.Type) ?? context.TypeInfo.Type;
				var isNullable = Nullable.GetUnderlyingType(context.TypeInfo.Type) is not null;

				// Custom converters with explicit schema providers override the boolean `true` / empty `{}`
				// emitted by default when System.Text.Json encounters a custom JsonConverter.
				if (context.PropertyInfo?.CustomConverter is IJsonSchemaProvider propProvider)
				{
					var custom = propProvider.CreateSchema(effectiveType);
					if (custom is not null)
						return WrapNullable(custom, isNullable);
				}
				else if (converterSchemas.TryGetValue(effectiveType, out var registeredProvider))
				{
					var custom = registeredProvider.CreateSchema(effectiveType);
					if (custom is not null)
						return WrapNullable(custom, isNullable);
				}
				else if (effectiveType == typeof(Version))
				{
					var versionSchema = new JsonObject
					{
						["type"] = "string",
						["pattern"] = @"^\d+\.\d+(\.\d+){0,2}$",
					};
					return WrapNullable(versionSchema, isNullable);
				}
				else if (effectiveType.IsEnum && effectiveType.IsDefined(typeof(FlagsAttribute), inherit: false))
				{
					var flagsSchema = new JsonObject
					{
						["type"] = new JsonArray("string", "integer"),
					};
					return WrapNullable(flagsSchema, isNullable);
				}

				if (schema is not JsonObject obj)
					return schema;

				// Allow "$schema" at the root level (both directly on object roots and inside polymorphic anyOf branches).
				if (context.Path.IsEmpty)
				{
					obj["$schema"] = Draft202012;
					if (!string.IsNullOrWhiteSpace(title))
						obj["title"] = title;

					AllowDollarSchemaProperty(obj);
				}

				return obj;
			},
		};

		var result = options.GetJsonSchemaAsNode(rootType, exporterOptions);
		if (result is JsonObject rootObj)
			return rootObj;

		return new JsonObject
		{
			["$schema"] = Draft202012,
			["title"] = title ?? rootType.Name,
		};
	}

	private static void AllowDollarSchemaProperty(JsonObject root)
	{
		if (root.TryGetPropertyValue("properties", out var propsNode) && propsNode is JsonObject props)
		{
			props["$schema"] ??= new JsonObject { ["type"] = "string" };
			return;
		}

		if (root.TryGetPropertyValue("anyOf", out var anyOfNode) && anyOfNode is JsonArray anyOf)
		{
			foreach (var item in anyOf.OfType<JsonObject>())
			{
				if (item.TryGetPropertyValue("properties", out var branchPropsNode) && branchPropsNode is JsonObject branchProps)
					branchProps["$schema"] ??= new JsonObject { ["type"] = "string" };
			}
		}
	}

	private static JsonNode WrapNullable(JsonObject schema, bool isNullable)
	{
		if (!isNullable)
			return schema;

		if (schema.TryGetPropertyValue("type", out var typeNode))
		{
			if (typeNode is JsonValue typeVal && typeVal.TryGetValue<string>(out var singleType))
			{
				schema["type"] = new JsonArray(singleType, "null");
				return schema;
			}

			if (typeNode is JsonArray typeArray)
			{
				if (!typeArray.Any(static n => n is JsonValue v && v.TryGetValue<string>(out var s) && s == "null"))
					typeArray.Add("null");
				return schema;
			}
		}

		return new JsonObject
		{
			["anyOf"] = new JsonArray(schema, new JsonObject { ["type"] = "null" }),
		};
	}

	private static Type? FindConverterTargetType(Type converterType)
	{
		for (var current = converterType; current is not null && current != typeof(object); current = current.BaseType)
		{
			if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(JsonConverter<>))
				return current.GetGenericArguments()[0];
		}

		return null;
	}
}
