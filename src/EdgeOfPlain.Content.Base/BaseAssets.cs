using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Localization;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Content.Base;

public static class BaseAssets
{
	private static readonly Lazy<LocalizationStore> _fallbackLocalization = new(BuildFallbackLocalization);

	public static AssemblyResourceFileSystem Content { get; } = new(typeof(BaseAssets).Assembly);

	/// <summary>
	/// Walks up from the executable and working directories to find the repository's
	/// <c>res/base</c> folder (containing <c>Contents</c>). Returns <see langword="null"/> if not found.
	/// </summary>
	public static string? LocateDebugContentDirectory()
	{
		string[] starts = [AppContext.BaseDirectory, Directory.GetCurrentDirectory()];
		foreach (var start in starts)
		{
			if (string.IsNullOrWhiteSpace(start)) continue;
			var directory = new DirectoryInfo(start);
			for (var depth = 0; depth < 10 && directory is not null; depth++, directory = directory.Parent)
			{
				var candidate = Path.Combine(directory.FullName, "res", "base");
				if (Directory.Exists(Path.Combine(candidate, "Contents")))
					return Path.GetFullPath(candidate);
			}
		}

		return null;
	}

	/// <summary>
	/// Creates a read-only file system that overlays files from <paramref name="diskDirectory"/>
	/// on top of embedded <see cref="Content"/>. Newly created disk files are visible, edited disk
	/// files shadow embedded resources, embedded-only assets (such as merged atlases) stay visible,
	/// and <c>.import</c> files are ignored. Disposing the returned file system does not dispose
	/// <see cref="Content"/>.
	/// </summary>
	public static IFileSystem CreateOverlayContent(string diskDirectory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(diskDirectory);
		var fullPath = Path.GetFullPath(diskDirectory);
		if (!Directory.Exists(fullPath))
			throw new DirectoryNotFoundException($"Base content override directory '{fullPath}' does not exist.");

		return new DiskOverlayFileSystem(fullPath, Content);
	}

	/// <summary>
	/// Returns an overlay file system when <paramref name="overrideDirectory"/> exists or (in Debug builds)
	/// when <see cref="LocateDebugContentDirectory"/> finds <c>res/base</c>; otherwise returns <see cref="Content"/>.
	/// </summary>
	public static IFileSystem CreateRuntimeContent(string? overrideDirectory = null)
	{
		if (!string.IsNullOrWhiteSpace(overrideDirectory) && Directory.Exists(overrideDirectory))
			return CreateOverlayContent(overrideDirectory);

#if DEBUG
		if (LocateDebugContentDirectory() is { } debugDirectory)
			return CreateOverlayContent(debugDirectory);
#endif

		return Content;
	}

	public static void LoadLocalizationInto(LocalizationStore target)
	{
		ArgumentNullException.ThrowIfNull(target);

		var bundlers = new UPath("/Bundlers");
		if (!Content.DirectoryExists(bundlers)) return;

		foreach (var file in Content.EnumerateFiles(bundlers, "*.ftl", SearchOption.TopDirectoryOnly))
		{
			var language = Path.GetFileNameWithoutExtension(file.FullName);
			if (string.IsNullOrWhiteSpace(language)) continue;

			target.RegisterResource(language, Content.ReadAllText(file));
		}
	}

	internal static string GetFallbackMessage(
		CultureInfo language,
		string id,
		params (string Name, object? Value)[] arguments)
		=> _fallbackLocalization.Value.GetMessage(language, id, arguments);

	private static LocalizationStore BuildFallbackLocalization()
	{
		var store = new LocalizationStore(CultureInfo.GetCultureInfo(LocalizationStore.DefaultLanguage));
		LoadLocalizationInto(store);
		store.LoadAll();
		return store;
	}

	private sealed class DiskOverlayFileSystem : ReadOnlyFileSystem
	{
		private readonly PhysicalFileSystem _physical;
		private readonly SubFileSystem _disk;
		private readonly IFileSystem _fallback;

		public DiskOverlayFileSystem(string diskDirectory, IFileSystem fallback)
			: base(null, false)
		{
			_physical = new PhysicalFileSystem();
			try
			{
				var mount = _physical.ConvertPathFromInternal(diskDirectory);
				_disk = new SubFileSystem(_physical, mount, owned: false);
			}
			catch
			{
				_physical.Dispose();
				throw;
			}

			_fallback = fallback;
		}

		protected override bool FileExistsImpl(UPath path)
			=> (!IsIgnored(path) && _disk.FileExists(path)) || _fallback.FileExists(path);

		protected override bool DirectoryExistsImpl(UPath path)
			=> _disk.DirectoryExists(path) || _fallback.DirectoryExists(path);

		protected override Stream OpenFileImpl(UPath path, FileMode mode, FileAccess access, FileShare share = FileShare.None)
		{
			if (mode != FileMode.Open || (access & FileAccess.Write) != 0)
				throw new IOException(FileSystemIsReadOnly);

			if (!IsIgnored(path) && _disk.FileExists(path))
				return _disk.OpenFile(path, mode, access, share);

			return _fallback.OpenFile(path, mode, access, share);
		}

		protected override long GetFileLengthImpl(UPath path)
			=> !IsIgnored(path) && _disk.FileExists(path)
				? _disk.GetFileLength(path)
				: _fallback.GetFileLength(path);

		protected override FileAttributes GetAttributesImpl(UPath path)
		{
			if (!IsIgnored(path) && (_disk.FileExists(path) || _disk.DirectoryExists(path)))
				return _disk.GetAttributes(path) | FileAttributes.ReadOnly;

			return _fallback.GetAttributes(path);
		}

		protected override DateTime GetCreationTimeImpl(UPath path)
			=> ExistsOnDisk(path) ? _disk.GetCreationTime(path) : _fallback.GetCreationTime(path);

		protected override DateTime GetLastAccessTimeImpl(UPath path)
			=> ExistsOnDisk(path) ? _disk.GetLastAccessTime(path) : _fallback.GetLastAccessTime(path);

		protected override DateTime GetLastWriteTimeImpl(UPath path)
			=> ExistsOnDisk(path) ? _disk.GetLastWriteTime(path) : _fallback.GetLastWriteTime(path);

		protected override bool TryResolveLinkTargetImpl(UPath linkPath, out UPath resolvedPath)
		{
			resolvedPath = linkPath;
			return false;
		}

		protected override (IFileSystem FileSystem, UPath Path) ResolvePathImpl(UPath path)
			=> ExistsOnDisk(path) ? (_disk, path) : (_fallback, path);

		protected override IEnumerable<UPath> EnumeratePathsImpl(
			UPath path,
			string searchPattern,
			SearchOption searchOption,
			SearchTarget searchTarget)
		{
			var inDisk = _disk.DirectoryExists(path);
			var inFallback = _fallback.DirectoryExists(path);
			if (!inDisk && !inFallback)
				throw new DirectoryNotFoundException($"Could not find a part of the path `{path}`.");

			var seen = new HashSet<UPath>(UPathComparer.OrdinalIgnoreCase);
			var results = new List<UPath>();

			if (inDisk)
			{
				foreach (var entry in _disk.EnumeratePaths(path, searchPattern, searchOption, searchTarget))
				{
					if (IsIgnored(entry)) continue;
					if (seen.Add(entry)) results.Add(entry);
				}
			}

			if (inFallback)
			{
				foreach (var entry in _fallback.EnumeratePaths(path, searchPattern, searchOption, searchTarget))
				{
					if (seen.Add(entry)) results.Add(entry);
				}
			}

			results.Sort(static (left, right) => string.CompareOrdinal(left.FullName, right.FullName));
			return results;
		}

		protected override IEnumerable<FileSystemItem> EnumerateItemsImpl(
			UPath path,
			SearchOption searchOption,
			SearchPredicate? searchPredicate)
		{
			var inDisk = _disk.DirectoryExists(path);
			var inFallback = _fallback.DirectoryExists(path);
			if (!inDisk && !inFallback)
				throw new DirectoryNotFoundException($"Could not find a part of the path `{path}`.");

			var seen = new HashSet<UPath>(UPathComparer.OrdinalIgnoreCase);
			var results = new List<FileSystemItem>();

			if (inDisk)
			{
				foreach (var item in _disk.EnumerateItems(path, searchOption, searchPredicate))
				{
					if (IsIgnored(item.Path)) continue;
					if (seen.Add(item.Path))
					{
						var copy = item;
						copy.FileSystem = this;
						copy.Attributes |= FileAttributes.ReadOnly;
						results.Add(copy);
					}
				}
			}

			if (inFallback)
			{
				foreach (var item in _fallback.EnumerateItems(path, searchOption, searchPredicate))
				{
					if (seen.Add(item.Path))
					{
						var copy = item;
						copy.FileSystem = this;
						results.Add(copy);
					}
				}
			}

			results.Sort(static (left, right) => string.CompareOrdinal(left.Path.FullName, right.Path.FullName));
			return results;
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_disk.Dispose();
				_physical.Dispose();
			}

			base.Dispose(disposing);
		}

		private bool ExistsOnDisk(UPath path)
			=> !IsIgnored(path) && (_disk.FileExists(path) || _disk.DirectoryExists(path));

		private static bool IsIgnored(UPath path)
			=> path.FullName.EndsWith(".import", StringComparison.OrdinalIgnoreCase);
	}
}
