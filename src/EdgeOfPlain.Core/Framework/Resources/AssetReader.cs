using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EdgeOfPlain.Core.Framework.IO;
using Zio;

namespace EdgeOfPlain.Core.Framework.Resources;

public sealed class AssetReader
{
	private readonly Lock _gate = new();
	private readonly Dictionary<Type, ResourceOperator> _registry = [];
	private FrozenDictionary<Type, ResourceOperator> _operators = FrozenDictionary<Type, ResourceOperator>.Empty;
	private readonly Func<IFileSystem> _fileSystemProvider;

	public AssetReader(IFileSystem fileSystem)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);
		_fileSystemProvider = () => fileSystem;
	}

	public AssetReader(Func<IFileSystem> fileSystemProvider)
	{
		ArgumentNullException.ThrowIfNull(fileSystemProvider);
		_fileSystemProvider = fileSystemProvider;
	}

	public IFileSystem FileSystem => _fileSystemProvider();

	public IReadOnlyCollection<Type> RegisteredTypes => _operators.Keys;

	public AssetReader RegisterDefaultOperators()
	{
		TryRegister(TextOperatorBuilder.Build);
		TryRegister(BufferOperatorBuilder.Build);
		TryRegister(TextureAtlasOperatorBuilder.Build);
		return this;
	}

	public void Register<T>(ResourceOperator<T> resourceOperator)
	{
		ArgumentNullException.ThrowIfNull(resourceOperator);

		lock (_gate)
		{
			if (!_registry.TryAdd(typeof(T), resourceOperator))
				throw new ArgumentException($"operator of '{typeof(T)}' is already registered", nameof(resourceOperator));

			_operators = _registry.ToFrozenDictionary();
		}
	}

	public bool TryRegister<T>(ResourceOperator<T> resourceOperator)
	{
		ArgumentNullException.ThrowIfNull(resourceOperator);

		lock (_gate)
		{
			if (!_registry.TryAdd(typeof(T), resourceOperator)) return false;

			_operators = _registry.ToFrozenDictionary();
			return true;
		}
	}

	public bool IsRegistered<T>() => _operators.ContainsKey(typeof(T));

	public bool Unregister<T>()
	{
		lock (_gate)
		{
			if (!_registry.Remove(typeof(T))) return false;

			_operators = _registry.ToFrozenDictionary();
			return true;
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			_registry.Clear();
			_operators = FrozenDictionary<Type, ResourceOperator>.Empty;
		}
	}

	public T Load<T>(UPath sourcePath)
	{
		var resourceOperator = Operator<T>();
		using var stream = _fileSystemProvider().OpenReadShared(sourcePath);
		return (T)resourceOperator.Loader(stream);
	}

	public async ValueTask<T> LoadAsync<T>(UPath sourcePath, CancellationToken cancellationToken = default)
	{
		var resourceOperator = Operator<T>();
		await using var stream = _fileSystemProvider().OpenReadShared(sourcePath);

		return resourceOperator.AsyncLoader is { } asyncLoader
			? (T)await asyncLoader(stream, cancellationToken).ConfigureAwait(false)
			: (T)resourceOperator.Loader(stream);
	}

	public void Save<T>(T resource, UPath sourcePath)
	{
		var resourceOperator = Operator<T>();
		var saver = resourceOperator.Saver ?? throw UnsupportedSave<T>();

		using var stream = OpenWrite(sourcePath);
		saver(stream, resource!);
	}

	public async ValueTask SaveAsync<T>(T resource, UPath sourcePath, CancellationToken cancellationToken = default)
	{
		var resourceOperator = Operator<T>();
		var asyncSaver = resourceOperator.AsyncSaver;
		var saver = resourceOperator.Saver;

		if (asyncSaver is null && saver is null) throw UnsupportedSave<T>();

		await using var stream = OpenWrite(sourcePath);

		if (asyncSaver is not null)
		{
			await asyncSaver(stream, resource!, cancellationToken).ConfigureAwait(false);
			return;
		}

		saver?.Invoke(stream, resource!);
	}

	private Stream OpenWrite(UPath sourcePath)
	{
		var fileSystem = _fileSystemProvider();
		fileSystem.CreateParentDirectory(sourcePath);
		return fileSystem.OpenFile(sourcePath, FileMode.Create, FileAccess.Write);
	}

	private ResourceOperator<T> Operator<T>()
	{
		if (_operators.TryGetValue(typeof(T), out var resourceOperator)) return (ResourceOperator<T>)resourceOperator;

		throw new InvalidOperationException($"no resource operator is registered for '{typeof(T)}'");
	}

	private static NotSupportedException UnsupportedSave<T>()
		=> new($"resource operator of '{typeof(T)}' does not support saving");
}
