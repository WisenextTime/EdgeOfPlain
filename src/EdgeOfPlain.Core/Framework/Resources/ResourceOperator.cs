using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeOfPlain.Core.Framework.Resources;

public abstract class ResourceOperator
{
	internal abstract Func<Stream, object> Loader { get; }
	internal abstract Func<Stream, CancellationToken, ValueTask<object>>? AsyncLoader { get; }
	internal abstract Action<Stream, object>? Saver { get; }
	internal abstract Func<Stream, object, CancellationToken, ValueTask>? AsyncSaver { get; }
}

public sealed class ResourceOperator<T>(
	Func<Stream, T> loader,
	Action<Stream, T>? saver = null,
	Func<Stream, CancellationToken, ValueTask<T>>? asyncLoader = null,
	Func<Stream, T, CancellationToken, ValueTask>? asyncSaver = null) : ResourceOperator
{
	private readonly Func<Stream, object> _loader = stream => loader(stream)!;

	private readonly Func<Stream, CancellationToken, ValueTask<object>>? _asyncLoader = asyncLoader is null
		? null
		: async (stream, cancellationToken) => (await asyncLoader(stream, cancellationToken).ConfigureAwait(false))!;

	private readonly Action<Stream, object>? _saver = saver is null
		? null
		: (stream, resource) => saver(stream, (T)resource);

	private readonly Func<Stream, object, CancellationToken, ValueTask>? _asyncSaver = asyncSaver is null
		? null
		: (stream, resource, cancellationToken) => asyncSaver(stream, (T)resource, cancellationToken);

	internal override Func<Stream, object> Loader => _loader;
	internal override Func<Stream, CancellationToken, ValueTask<object>>? AsyncLoader => _asyncLoader;
	internal override Action<Stream, object>? Saver => _saver;
	internal override Func<Stream, object, CancellationToken, ValueTask>? AsyncSaver => _asyncSaver;
}
