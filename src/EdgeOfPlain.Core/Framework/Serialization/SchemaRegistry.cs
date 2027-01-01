using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.Core.Framework.Serialization;

public sealed class SchemaRegistry(LocalizationStore? localization = null)
{
	private readonly Lock _gate = new();
	private readonly LocalizationStore _localization = localization ?? LocalizationStore.DefaultFallback;
	private readonly List<JsonConverter> _converters = [];
	private readonly List<Type> _types = [];
	private readonly Dictionary<string, Type> _byName = new(StringComparer.Ordinal);
	private readonly Dictionary<Type, string> _byType = [];
	private readonly Dictionary<Type, List<Type>> _derivedByBase = [];

	private JsonSerializerOptions? _options;
	private JsonSerializerOptions? _indentedOptions;
	private FrozenSet<Type>? _typesSnapshot;
	private FrozenDictionary<string, Type>? _byNameSnapshot;
	private FrozenDictionary<Type, string>? _byTypeSnapshot;
	private int _version;
	private bool _sealed;

	public LocalizationStore Localization => _localization;

	public static JsonSerializerOptions DefaultOptions { get; } = CreateDefaultOptions();

	private static JsonSerializerOptions CreateDefaultOptions()
		=> new SchemaRegistry().RegisterDefaultConverters().Options;

	public int Version => Volatile.Read(ref _version);

	public bool IsSealed
	{
		get
		{
			lock (_gate) return _sealed;
		}
	}

	public FrozenSet<Type> Types
	{
		get
		{
			lock (_gate) return _typesSnapshot ??= _types.ToFrozenSet();
		}
	}

	public FrozenDictionary<string, Type> ByName
	{
		get
		{
			lock (_gate) return _byNameSnapshot ??= _byName.ToFrozenDictionary(StringComparer.Ordinal);
		}
	}

	public FrozenDictionary<Type, string> ByType
	{
		get
		{
			lock (_gate) return _byTypeSnapshot ??= _byType.ToFrozenDictionary();
		}
	}

	public JsonSerializerOptions Options
	{
		get
		{
			lock (_gate) return _options ??= CreateOptionsLocked(writeIndented: false);
		}
	}

	public JsonSerializerOptions IndentedOptions
	{
		get
		{
			lock (_gate) return _indentedOptions ??= CreateOptionsLocked(writeIndented: true);
		}
	}

	public SchemaRegistry RegisterDefaultConverters()
	{
		RegisterConverter(new Fixed64Converter());
		RegisterConverter(new Vector2DConverter());
		RegisterConverter(new NineSliceJsonConverter());
		RegisterConverter(new ColorFJsonConverter());
		RegisterConverter(new TriggerModeConverter(_localization));
		RegisterConverter(new TriggerValueConverter(_localization));
		return this;
	}

	public void RegisterConverter(JsonConverter converter)
	{
		ArgumentNullException.ThrowIfNull(converter);

		lock (_gate)
		{
			ThrowIfSealedLocked();
			var type = converter.GetType();
			var index = _converters.FindIndex(existing => existing.GetType() == type);
			if (index >= 0)
				_converters[index] = converter;
			else
				_converters.Add(converter);

			InvalidateLocked();
		}
	}

	public void RegisterConverter<TConverter>() where TConverter : JsonConverter, new()
		=> RegisterConverter(new TConverter());

	public void RegisterType(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		if (type.IsAbstract || type.IsGenericTypeDefinition)
			throw new ArgumentException($"'{type}' must be a concrete type", nameof(type));

		var polymorphicBases = FindPolymorphicBases(type);
		if (polymorphicBases.Count == 0)
			throw new ArgumentException(
				$"'{type}' does not derive from any [PolymorphicType] base type.", nameof(type));

		var discriminator = DiscriminatorOf(type);

		lock (_gate)
		{
			ThrowIfSealedLocked();
			if (_byType.ContainsKey(type))
				throw new InvalidOperationException($"Type '{type}' is already registered.");

			if (_byName.TryGetValue(discriminator, out var owner))
			{
				// Allow distinct polymorphic hierarchies to reuse a short discriminator only if they don't share a base.
				var sharesBase = polymorphicBases.Any(b => _derivedByBase.TryGetValue(b, out var list) && list.Contains(owner));
				if (sharesBase)
					throw new InvalidOperationException(
						$"Type name '{discriminator}' is already registered to '{owner.Name}'.");
			}
			else
			{
				_byName.Add(discriminator, type);
			}

			_byType.Add(type, discriminator);
			_types.Add(type);

			foreach (var baseType in polymorphicBases)
			{
				if (!_derivedByBase.TryGetValue(baseType, out var derived))
				{
					derived = [];
					_derivedByBase.Add(baseType, derived);
				}

				derived.Add(type);
			}

			InvalidateLocked();
		}
	}

	public void RegisterType<T>() => RegisterType(typeof(T));

	public bool TryUnregisterType(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		lock (_gate)
		{
			ThrowIfSealedLocked();
			if (!_byType.Remove(type, out var discriminator)) return false;

			if (_byName.TryGetValue(discriminator, out var owner) && owner == type)
				_byName.Remove(discriminator);

			_types.Remove(type);

			foreach (var baseType in FindPolymorphicBases(type))
			{
				if (_derivedByBase.TryGetValue(baseType, out var derived))
				{
					derived.Remove(type);
					if (derived.Count == 0) _derivedByBase.Remove(baseType);
				}
			}

			InvalidateLocked();
			return true;
		}
	}

	public void UnregisterType(Type type)
	{
		if (!TryUnregisterType(type))
			throw new InvalidOperationException($"Type '{type}' is not registered.");
	}

	public IReadOnlyList<SchemaDerivedType> BuildDerivedTypes<TBase>()
		=> BuildDerivedTypes(typeof(TBase));

	public IReadOnlyList<SchemaDerivedType> BuildDerivedTypes(Type baseType)
	{
		ArgumentNullException.ThrowIfNull(baseType);

		lock (_gate)
		{
			if (!_derivedByBase.TryGetValue(baseType, out var derived))
				return [];

			var result = new List<SchemaDerivedType>(derived.Count);
			foreach (var type in derived)
				result.Add(new SchemaDerivedType(type, _byType[type]));
			return result;
		}
	}

	public string Discriminator(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		lock (_gate)
			return _byType.TryGetValue(type, out var name) ? name : DiscriminatorOf(type);
	}

	public T? Deserialize<T>(string json)
	{
		var options = Options;
		if (json.Contains("\"$schema\"", StringComparison.Ordinal))
		{
			var node = JsonNode.Parse(
				json,
				nodeOptions: new JsonNodeOptions { PropertyNameCaseInsensitive = true },
				documentOptions: new JsonDocumentOptions
				{
					CommentHandling = options.ReadCommentHandling,
					AllowTrailingCommas = options.AllowTrailingCommas,
				});
			if (node is JsonObject obj && obj.Remove("$schema"))
				return obj.Deserialize<T>(options);
		}

		return JsonSerializer.Deserialize<T>(json, options);
	}

	public string Serialize<T>(T value, bool indented = false)
		=> JsonSerializer.Serialize(value, indented ? IndentedOptions : Options);

	public JsonObject ExportJsonSchema<T>(string? title = null)
		=> ExportJsonSchema(typeof(T), title);

	public JsonObject ExportJsonSchema(Type rootType, string? title = null)
	{
		ArgumentNullException.ThrowIfNull(rootType);

		JsonSerializerOptions options;
		JsonConverter[] converters;
		lock (_gate)
		{
			options = _options ??= CreateOptionsLocked(writeIndented: false);
			converters = [.. _converters];
		}

		return JsonSchemaBuilder.Export(options, rootType, converters, title);
	}

	public void Refresh()
	{
		lock (_gate) InvalidateLocked();
	}

	public void Seal()
	{
		lock (_gate)
		{
			if (_sealed) return;
			InvalidateLocked();
			_sealed = true;
		}
	}

	private void ThrowIfSealedLocked()
	{
		if (_sealed) throw new InvalidOperationException("Schema registry is already sealed.");
	}

	public static string DiscriminatorOf(Type type)
		=> type.GetCustomAttributes(typeof(ContentTypeNameAttribute), true) is [ContentTypeNameAttribute name, ..]
			? name.Name
			: type.Name;

	private static List<Type> FindPolymorphicBases(Type type)
	{
		var bases = new List<Type>();
		for (var current = type.BaseType; current is not null && current != typeof(object); current = current.BaseType)
		{
			if (current.GetCustomAttribute<PolymorphicTypeAttribute>(inherit: false) is not null)
				bases.Add(current);
		}

		foreach (var iface in type.GetInterfaces())
		{
			if (iface.GetCustomAttribute<PolymorphicTypeAttribute>(inherit: false) is not null)
				bases.Add(iface);
		}

		return bases;
	}

	private void InvalidateLocked()
	{
		_options = null;
		_indentedOptions = null;
		_typesSnapshot = null;
		_byNameSnapshot = null;
		_byTypeSnapshot = null;
		Interlocked.Increment(ref _version);
	}

	private JsonSerializerOptions CreateOptionsLocked(bool writeIndented)
	{
		var mappings = new Dictionary<Type, JsonDerivedType[]>(_derivedByBase.Count);
		foreach (var (baseType, derived) in _derivedByBase)
		{
			var list = new JsonDerivedType[derived.Count];
			for (var i = 0; i < derived.Count; i++)
			{
				var type = derived[i];
				list[i] = new JsonDerivedType(type, _byType[type]);
			}

			mappings[baseType] = list;
		}

		var resolver = new DefaultJsonTypeInfoResolver();
		resolver.Modifiers.Add(typeInfo =>
		{
			if (!mappings.TryGetValue(typeInfo.Type, out var derivedTypes) || derivedTypes.Length == 0)
				return;

			var polymorphism = new JsonPolymorphismOptions
			{
				TypeDiscriminatorPropertyName = "type",
				IgnoreUnrecognizedTypeDiscriminators = false,
				UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization,
			};

			foreach (var derived in derivedTypes)
				polymorphism.DerivedTypes.Add(derived);

			typeInfo.PolymorphismOptions = polymorphism;
		});

		var options = new JsonSerializerOptions
		{
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			PropertyNameCaseInsensitive = true,
			IncludeFields = true,
			ReadCommentHandling = JsonCommentHandling.Skip,
			AllowTrailingCommas = true,
			AllowOutOfOrderMetadataProperties = true,
			WriteIndented = writeIndented,
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
			TypeInfoResolver = resolver,
		};

		if (writeIndented)
		{
			options.IndentCharacter = '\t';
			options.IndentSize = 1;
		}

		// Register custom converters BEFORE the generic string enum converter so specialized
		// converters (TriggerModeConverter, TriggerComparisonConverter) take precedence.
		foreach (var converter in _converters)
			options.Converters.Add(converter);

		options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true));

		return options;
	}
}
