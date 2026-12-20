using System;
using System.IO;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Core.Framework.IO;

public sealed class FileMountTable : IDisposable
{
	public const string AssetsRoot = "/assets";
	public const string DataRoot = "/data";
	public const string ModsRoot = "/mod";

	public static readonly UPath Assets = new(AssetsRoot);
	public static readonly UPath Data = new(DataRoot);
	public static readonly UPath Mods = new(ModsRoot);

	private readonly MountFileSystem _root;
	private bool _disposed;

	public FileMountTable()
	{
		_root = new MountFileSystem();
	}

	public FileMountTable(string dataDirectory, string modDirectory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
		ArgumentException.ThrowIfNullOrWhiteSpace(modDirectory);

		var physical = new PhysicalFileSystem();
		var root = new MountFileSystem();

		try
		{
			root.Mount(Data, CreateDirectoryMount(physical, dataDirectory));
			root.Mount(Mods, CreateDirectoryMount(physical, modDirectory));
		}
		catch
		{
			root.Dispose();
			throw;
		}

		_root = root;
	}

	public IFileSystem Root
	{
		get
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			return _root;
		}
	}

	public void Mount(UPath path, IFileSystem fileSystem)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		ArgumentNullException.ThrowIfNull(fileSystem);
		_root.Mount(path, fileSystem);
	}

	public IFileSystem Unmount(UPath path)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		return _root.Unmount(path);
	}

	public bool TryGetMounted(UPath path, out IFileSystem fileSystem)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (_root.GetMounts().TryGetValue(path, out var mounted))
		{
			fileSystem = mounted;
			return true;
		}

		fileSystem = null!;
		return false;
	}

	public void Dispose()
	{
		if (_disposed) return;
		_disposed = true;
		_root.Dispose();
	}

	private static SubFileSystem CreateDirectoryMount(IFileSystem physical, string directory)
	{
		var hostPath = Path.GetFullPath(directory);
		var mount = physical.ConvertPathFromInternal(hostPath);
		return physical.GetOrCreateSubFileSystem(mount);
	}
}
