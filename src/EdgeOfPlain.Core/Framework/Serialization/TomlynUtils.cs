using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using Tomlyn;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Core.Framework.Serialization;

public static class TomlynUtils
{
	private sealed class PolymorphicProvider(
		Func<int> versionProvider,
		Action<Dictionary<Type, IReadOnlyList<TomlDerivedType>>> populateMappings)
	{
		public Func<int> VersionProvider { get; } = versionProvider;
		public Action<Dictionary<Type, IReadOnlyList<TomlDerivedType>>> PopulateMappings { get; } = populateMappings;
		public int LastVersion { get; set; } = -1;
	}

	private static readonly Lock _gate = new();
	private static readonly List<TomlConverter> _converters = [];
	private static readonly List<PolymorphicProvider> _providers = [];
	private static TomlSerializerOptions _options = CreateOptions();
	private static int _providerVersion;
	private static int _seenProviderVersion;

	public static TomlSerializerOptions Options
	{
		get
		{
			if (!HasChanges())
				return Volatile.Read(ref _options);

			lock (_gate)
			{
				if (HasChangesLocked())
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
			var type = converter.GetType();
			var index = _converters.FindIndex(existing => existing.GetType() == type);
			if (index >= 0)
				_converters[index] = converter;
			else
				_converters.Add(converter);

			RebuildLocked();
		}
	}

	public static void RegisterConverter<TConverter>() where TConverter : TomlConverter, new()
		=> RegisterConverter(new TConverter());

	public static void RegisterPolymorphicProvider(
		Func<int> versionProvider,
		Action<Dictionary<Type, IReadOnlyList<TomlDerivedType>>> populateMappings)
	{
		ArgumentNullException.ThrowIfNull(versionProvider);
		ArgumentNullException.ThrowIfNull(populateMappings);

		lock (_gate)
		{
			_providers.Add(new PolymorphicProvider(versionProvider, populateMappings));
			_providerVersion++;
			RebuildLocked();
		}
	}

	public static void Refresh()
	{
		lock (_gate) RebuildLocked();
	}

	private static bool HasChanges()
	{
		if (Volatile.Read(ref _providerVersion) != Volatile.Read(ref _seenProviderVersion))
			return true;

		lock (_gate)
		{
			return HasChangesLocked();
		}
	}

	private static bool HasChangesLocked()
	{
		if (_providerVersion != _seenProviderVersion)
			return true;

		foreach (var provider in _providers)
		{
			if (provider.VersionProvider() != provider.LastVersion)
				return true;
		}

		return false;
	}

	private static void RebuildLocked()
	{
		_options = CreateOptions();
		_seenProviderVersion = _providerVersion;
		foreach (var provider in _providers)
			provider.LastVersion = provider.VersionProvider();
	}

	private static TomlSerializerOptions CreateOptions()
	{
		var mappings = new Dictionary<Type, IReadOnlyList<TomlDerivedType>>();
		foreach (var provider in _providers)
			provider.PopulateMappings(mappings);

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
