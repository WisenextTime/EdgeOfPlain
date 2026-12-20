using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Game.Maps;
using Tomlyn;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Framework.Serialization;

public sealed class SchemaRegistry
{
	private readonly Lock _gate = new();
	private readonly LocalizationStore _localization;
	private readonly List<TomlConverter> _converters = [];
	private readonly List<Type> _types = [];
	private readonly Dictionary<string, Type> _byName = new(StringComparer.Ordinal);
	private readonly Dictionary<Type, string> _byType = [];
	private readonly Dictionary<Type, List<Type>> _derivedByBase = [];

	private TomlSerializerOptions? _options;
	private FrozenSet<Type>? _typesSnapshot;
	private FrozenDictionary<string, Type>? _byNameSnapshot;
	private FrozenDictionary<Type, string>? _byTypeSnapshot;
	private int _version;
	private bool _sealed;

	public SchemaRegistry(LocalizationStore? localization = null)
	{
		_localization = localization ?? LocalizationStore.DefaultFallback;
	}

	public LocalizationStore Localization => _localization;

	public static TomlSerializerOptions DefaultOptions { get; } = CreateDefaultOptions();

	private static TomlSerializerOptions CreateDefaultOptions()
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

	public TomlSerializerOptions Options
	{
		get
		{
			lock (_gate) return _options ??= CreateOptionsLocked();
		}
	}

	public SchemaRegistry RegisterDefaultConverters()
	{
		RegisterConverter(new Fixed64Converter());
		RegisterConverter(new Vector2DConverter());
		RegisterConverter(new NineSliceSerializer());
		RegisterConverter(new ColorFSerializer());
		RegisterConverter(new TriggerModeConverter(_localization));
		RegisterConverter(new TriggerValueConverter(_localization));
		return this;
	}

	public void RegisterConverter(TomlConverter converter)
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

	public void RegisterConverter<TConverter>() where TConverter : TomlConverter, new()
		=> RegisterConverter(new TConverter());

	public void RegisterType(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		if (type.IsAbstract || type.IsGenericTypeDefinition)
			throw new ArgumentException($"'{type}' must be a concrete type", nameof(type));

		var polymorphicBases = FindPolymorphicBases(type);
		if (polymorphicBases.Count == 0)
			throw new ArgumentException(
				$"'{type}' does not derive from any [TomlPolymorphic] base type.", nameof(type));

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

	public IReadOnlyList<TomlDerivedType> BuildDerivedTypes<TBase>()
		=> BuildDerivedTypes(typeof(TBase));

	public IReadOnlyList<TomlDerivedType> BuildDerivedTypes(Type baseType)
	{
		ArgumentNullException.ThrowIfNull(baseType);

		lock (_gate)
		{
			if (!_derivedByBase.TryGetValue(baseType, out var derived))
				return [];

			var result = new List<TomlDerivedType>(derived.Count);
			foreach (var type in derived)
				result.Add(new TomlDerivedType(type, _byType[type]));
			return result;
		}
	}

	public string Discriminator(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		lock (_gate)
			return _byType.TryGetValue(type, out var name) ? name : DiscriminatorOf(type);
	}

	public T? Deserialize<T>(string toml)
		=> TomlSerializer.Deserialize<T>(toml, Options);

	public string Serialize<T>(T value)
		=> TomlSerializer.Serialize(value, Options);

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
			if (current.GetCustomAttribute<TomlPolymorphicAttribute>(inherit: false) is not null)
				bases.Add(current);
		}

		foreach (var iface in type.GetInterfaces())
		{
			if (iface.GetCustomAttribute<TomlPolymorphicAttribute>(inherit: false) is not null)
				bases.Add(iface);
		}

		return bases;
	}

	private void InvalidateLocked()
	{
		_options = null;
		_typesSnapshot = null;
		_byNameSnapshot = null;
		_byTypeSnapshot = null;
		Interlocked.Increment(ref _version);
	}

	private TomlSerializerOptions CreateOptionsLocked()
	{
		var mappings = new Dictionary<Type, IReadOnlyList<TomlDerivedType>>(_derivedByBase.Count);
		foreach (var (baseType, derived) in _derivedByBase)
		{
			var list = new List<TomlDerivedType>(derived.Count);
			foreach (var type in derived)
				list.Add(new TomlDerivedType(type, _byType[type]));
			mappings[baseType] = list;
		}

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
