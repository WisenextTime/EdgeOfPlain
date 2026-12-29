using System;
using System.IO;
using System.Threading;

namespace EdgeOfPlain.Client.Api.UI.Markup;

internal sealed class UiDevHotReloader : IDisposable
{
#if DEBUG
	private readonly FileSystemWatcher _watcher;
	private volatile bool _reloadPending;
	private long _reloadAfterTicks;

	private UiDevHotReloader(FileSystemWatcher watcher)
	{
		_watcher = watcher;
		_watcher.Changed += Schedule;
		_watcher.Created += Schedule;
		_watcher.Renamed += Schedule;
		_watcher.EnableRaisingEvents = true;
	}

	private void Schedule(object _, FileSystemEventArgs __)
	{
		Volatile.Write(ref _reloadAfterTicks, Environment.TickCount64 + 80);
		_reloadPending = true;
	}
#endif

	public static UiDevHotReloader? TryCreate(string? assetPath)
	{
#if DEBUG
		if (assetPath is null) return null;

		var devPath = UiXmlLoader.TryResolveDevFilePath(assetPath);
		if (devPath is null) return null;

		var directory = Path.GetDirectoryName(devPath);
		var fileName = Path.GetFileName(devPath);
		if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(fileName)) return null;

		var watcher = new FileSystemWatcher(directory, fileName)
		{
			NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
		};

		return new UiDevHotReloader(watcher);
#else
		return null;
#endif
	}

	public bool Poll()
	{
#if DEBUG
		if (!_reloadPending || Environment.TickCount64 < Volatile.Read(ref _reloadAfterTicks)) return false;
		_reloadPending = false;
		return true;
#else
		return false;
#endif
	}

	public void Dispose()
	{
#if DEBUG
		_watcher.Dispose();
#endif
	}
}
