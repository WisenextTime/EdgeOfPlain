using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using EdgeOfPlain.Core.Framework.IO;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Core.Framework.Logging;

public static class LogUtils
{
	public static readonly UPath CacheFile = FileMountTable.Data / "logs" / "latest.log";
	private static readonly Lock _gate = new();
	private static ILoggerFactory _defaultFactory = CreateConsoleFactory();
	private static ILoggerFactory _factory = _defaultFactory;

	public static ILogger<T> Logger<T>()
	{
		lock (_gate) return _factory.CreateLogger<T>();
	}

	public static ILogger Logger(Type type)
	{
		lock (_gate) return _factory.CreateLogger(type);
	}

	public static IDisposable InitFileSystem(IFileSystem fileSystem)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);

		var fileProvider = new FileLoggerProvider(fileSystem, CacheFile);
		var next = LoggerFactory.Create(builder => builder
			.AddConsole()
			.AddProvider(fileProvider));

		ILoggerFactory? previousToDispose = null;
		lock (_gate)
		{
			if (!ReferenceEquals(_factory, _defaultFactory))
				previousToDispose = _factory;
			_factory = next;
		}

		previousToDispose?.Dispose();
		return new LoggerScope(next, fileProvider);
	}

	private static ILoggerFactory CreateConsoleFactory()
		=> LoggerFactory.Create(static builder => builder.AddConsole());

	private sealed class LoggerScope(ILoggerFactory owned, FileLoggerProvider fileProvider) : IDisposable
	{
		private int _disposed;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

			lock (_gate)
			{
				if (ReferenceEquals(_factory, owned))
					_factory = _defaultFactory;
			}

			fileProvider.Dispose();
			owned.Dispose();
		}
	}
}

public class FileLoggerProvider(IFileSystem fileSystem, UPath logPath) : ILoggerProvider
{
	private Stream? _fileStream;
	private StreamWriter? _writer;
	private readonly Lock _gate = new();
	private bool _isDisposed;

	public class FileLogger(FileLoggerProvider provider, string categoryName) : ILogger
	{
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
			Func<TState, Exception?, string> formatter)
		{
			if (!IsEnabled(logLevel)) return;

			var message = formatter(state, exception);
			if (string.IsNullOrEmpty(message) && exception is null) return;

			var stringBuilder = new StringBuilder();
			stringBuilder.Append('[');
			stringBuilder.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
			stringBuilder.Append("] [");
			stringBuilder.Append(logLevel);
			stringBuilder.Append("] [");
			stringBuilder.Append(categoryName);
			stringBuilder.Append("] ");
			stringBuilder.Append(message);
			if (exception is not null)
			{
				stringBuilder.AppendLine();
				stringBuilder.Append(exception);
			}

			provider.WriteLine(stringBuilder.ToString());
		}

		public bool IsEnabled(LogLevel logLevel) => !provider._isDisposed && logLevel != LogLevel.None;

		public IDisposable BeginScope<TState>(TState state) where TState : notnull => EmptyScope.Instance;

		private sealed class EmptyScope : IDisposable
		{
			public static readonly EmptyScope Instance = new();

			public void Dispose() { }
		}
	}

	private void WriteLine(string line)
	{
		lock (_gate)
		{
			if (_isDisposed) return;

			var writer = GetOrCreateWriter();
			if (writer is null) return;

			writer.WriteLine(line);
			writer.Flush();
		}
	}

	private StreamWriter? GetOrCreateWriter()
	{
		if (_writer is not null) return _writer;

		try
		{
			fileSystem.CreateParentDirectory(logPath);
			_fileStream ??= fileSystem.OpenFile(logPath, FileMode.Create, FileAccess.Write, FileShare.Read);
			_writer = new StreamWriter(_fileStream, leaveOpen: true);
		}
		catch
		{
			return null;
		}

		return _writer;
	}

	public void Dispose()
	{
		lock (_gate)
		{
			if (_isDisposed) return;
			_isDisposed = true;
			_writer?.Dispose();
			_writer = null;
			_fileStream?.Dispose();
			_fileStream = null;
		}
		GC.SuppressFinalize(this);
	}

	public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);
}