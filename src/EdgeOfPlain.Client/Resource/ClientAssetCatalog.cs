using System;
using System.Collections.Generic;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Core.Framework.Resources;
using Zio;

namespace EdgeOfPlain.Client.Resource;

public sealed class ClientAssetCatalog : IDisposable
{
	private readonly ClientAssetStore _store = new();
	private AssetReader? _reader;

	public ClientAssetCatalog(AssetReader? reader = null)
	{
		_reader = reader;
	}

	public IReadOnlyDictionary<UPath, TextureData> Textures => _store.All<TextureData>();

	public void AttachReader(AssetReader reader)
	{
		ArgumentNullException.ThrowIfNull(reader);
		_reader = reader;
	}

	public T Get<T>(UPath key) where T : class
	{
		if (key.IsNull || key.IsEmpty)
			throw new ArgumentException("An asset key is required.", nameof(key));

		if (_store.TryGet<T>(key, out var value)) return value;

		var assets = _reader
		             ?? throw new KeyNotFoundException($"Asset '{key}' of type '{typeof(T).Name}' is not loaded.");
		if (!assets.IsRegistered<T>())
			throw new KeyNotFoundException($"Asset '{key}' of type '{typeof(T).Name}' is not loaded.");

		value = assets.Load<T>(key);
		if (value is null)
			throw new InvalidOperationException($"Resource operator of '{typeof(T).Name}' returned null for '{key}'.");

		_store.Set(key, value);

		return value;
	}

	public bool TryGet<T>(UPath key, out T value) where T : class
	{
		if (key.IsNull || key.IsEmpty)
			throw new ArgumentException("An asset key is required.", nameof(key));

		return _store.TryGet(key, out value);
	}

	public IReadOnlyDictionary<UPath, T> GetAll<T>() where T : class => _store.All<T>();

	internal void Add<T>(UPath key, T value) where T : class => _store.Set(key, value);

	public void Dispose()
	{
		foreach (var resource in _store.Values())
			(resource as IDisposable)?.Dispose();

		_store.Clear();
	}
}
