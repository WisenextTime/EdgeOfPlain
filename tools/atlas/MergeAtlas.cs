#!/usr/bin/env dotnet

#:property PublishAot = "false"
#:property AssemblyName = "EdgeOfPlain.Tools.MergeAtlas"
#:property ImplicitUsings = "disable"
#:property Nullable = "enable"

#:package SixLabors.ImageSharp@4.1.4
#:package Tomlyn@2.11.2

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Tomlyn;
using Tomlyn.Serialization;

namespace EdgeOfPlain.Tools.MergeAtlas;

internal static class Program
{
	private static int Main(string[] args)
	{
		if (args.Length == 0)
		{
			PrintUsage(Console.Out);
			return 2;
		}

		if (args.Any(static argument => argument is "-h" or "--help" or "-?"))
		{
			PrintUsage(Console.Out);
			return 0;
		}

		try
		{
			return Run(CommandLineOptions.Parse(args));
		}
		catch (UsageException exception)
		{
			Console.Error.WriteLine($"error: {exception.Message}");
			Console.Error.WriteLine();
			PrintUsage(Console.Error);
			return 2;
		}
		catch (ToolException exception)
		{
			Console.Error.WriteLine($"error: {exception.Message}");
			return 1;
		}
		catch (Exception exception)
		{
			Console.Error.WriteLine($"error: {exception.GetType().Name}: {exception.Message}");
			return 1;
		}
	}

	private static int Run(CommandLineOptions options)
	{
		var sourceDirectory = NormalizeDirectory(options.SourceDirectory, "source");
		if (!Directory.Exists(sourceDirectory))
			throw new ToolException($"Source directory '{sourceDirectory}' does not exist.");

		var targetDirectory = NormalizeDirectory(options.TargetDirectory, "target");
		if (File.Exists(targetDirectory))
			throw new UsageException($"Target '{targetDirectory}' is a file; pass a directory.");
		if (targetDirectory.Contains('#'))
		{
			throw new UsageException(
				$"Target directory '{targetDirectory}' contains '#', which the atlas key format " +
				"reserves as the sprite id separator.");
		}

		var configPaths = DiscoverConfigPaths(sourceDirectory, targetDirectory);
		if (configPaths.Count == 0)
			throw new ToolException($"No atlas.toml files found under '{sourceDirectory}'.");

		var governedDirectories = new HashSet<string>(StringComparer.FromComparison(PathUtil.Comparison));
		foreach (var configPath in configPaths)
			governedDirectories.Add(Path.GetDirectoryName(configPath)!);

		var excludeTargetFromInputs =
			PathUtil.IsUnderOrEqual(targetDirectory, sourceDirectory)
			&& !PathUtil.AreEqual(targetDirectory, sourceDirectory)
				? targetDirectory
				: null;

		Console.WriteLine($"Found {configPaths.Count} atlas.toml file(s) under {sourceDirectory}.");

		var succeeded = 0;
		var failed = 0;
		var totalSprites = 0;
		var totalPages = 0;

		for (var index = 0; index < configPaths.Count; index++)
		{
			var configPath = configPaths[index];

			try
			{
				var job = AtlasJob.Load(configPath, sourceDirectory, targetDirectory);
				var inputs = CollectInputs(job, governedDirectories, excludeTargetFromInputs);
				if (inputs.Count == 0)
					throw new ToolException("No png files found for this atlas.");

				var sprites = CreateSprites(inputs, job.ConfigDirectory);
				var pages = AtlasPacker.Pack(sprites, job.Config.PageSize);

				EnsureOutputDoesNotOverwriteInputs(inputs, pages, job.Target);

				var atlasText = AtlasTextWriter.Build(sprites, pages, job.Target);
				AtlasTextWriter.Validate(atlasText, sprites, pages);

				Console.WriteLine(
					$"[{index + 1}/{configPaths.Count}] {RelativeDisplay(configPath, sourceDirectory)}" +
					$" -> {RelativeDisplay(job.Target.AtlasPath, targetDirectory)}");

				PngPageWriter.Write(pages, job.Target);
				AtlasTextWriter.Write(job.Target.AtlasPath, atlasText);

				var usedArea = sprites.Sum(static sprite => (long)sprite.Width * sprite.Height);
				var pageArea = pages.Sum(static page => (long)page.Width * page.Height);
				var utilization = pageArea == 0 ? 0 : usedArea * 100.0 / pageArea;

				Console.WriteLine(
					$"  {sprites.Count} sprite(s), {pages.Count} page(s), " +
					$"{utilization.ToString("F1", CultureInfo.InvariantCulture)}% used.");

				succeeded++;
				totalSprites += sprites.Count;
				totalPages += pages.Count;
			}
			catch (Exception exception) when (
				exception is ToolException or IOException or UnauthorizedAccessException)
			{
				failed++;
				Console.Error.WriteLine(
					$"error: {RelativeDisplay(configPath, sourceDirectory)}: {exception.Message}");
			}
		}

		Console.WriteLine(
			$"Done: {succeeded} atlas(es) written, {failed} failed; " +
			$"{totalSprites} sprite(s) in {totalPages} page(s).");

		return failed == 0 ? 0 : 1;
	}

	private static string NormalizeDirectory(string path, string label)
	{
		if (string.IsNullOrWhiteSpace(path))
			throw new UsageException($"A {label} directory path is required.");

		return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
	}

	private static string RelativeDisplay(string path, string root)
	{
		var relative = Path.GetRelativePath(root, path);
		return relative == "." ? Path.GetFileName(path) : relative;
	}

	private static List<string> DiscoverConfigPaths(string sourceDirectory, string targetDirectory)
	{
		var excludeTarget =
			PathUtil.IsUnderOrEqual(targetDirectory, sourceDirectory)
			&& !PathUtil.AreEqual(targetDirectory, sourceDirectory);
		var enumerationOptions = new EnumerationOptions
		{
			RecurseSubdirectories = false,
			IgnoreInaccessible = true,
			AttributesToSkip = FileAttributes.ReparsePoint,
			ReturnSpecialDirectories = false,
		};
		var configPaths = new List<string>();

		void Scan(string directory)
		{
			foreach (var file in Directory.EnumerateFiles(directory, "*", enumerationOptions))
			{
				if (string.Equals(Path.GetFileName(file), "atlas.toml", PathUtil.Comparison))
					configPaths.Add(Path.GetFullPath(file));
			}

			foreach (var subdirectory in Directory.EnumerateDirectories(directory, "*", enumerationOptions))
			{
				var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(subdirectory));
				if (excludeTarget && PathUtil.IsUnderOrEqual(fullPath, targetDirectory))
					continue;

				Scan(fullPath);
			}
		}

		Scan(sourceDirectory);
		configPaths.Sort(StringComparer.FromComparison(PathUtil.Comparison));
		return configPaths;
	}

	private static List<string> CollectInputs(
		AtlasJob job,
		IReadOnlySet<string> governedDirectories,
		string? excludedDirectory)
	{
		var inputs = new List<string>();
		var skipped = new List<string>();

		void AddDirectory(string directory)
		{
			foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
			{
				if (!string.Equals(Path.GetExtension(file), ".png", StringComparison.OrdinalIgnoreCase))
					continue;

				var fullPath = Path.GetFullPath(file);
				if (excludedDirectory is not null
					&& PathUtil.IsUnderOrEqual(fullPath, excludedDirectory))
				{
					continue;
				}

				if (job.Target.LooksLikeGeneratedPage(fullPath))
				{
					skipped.Add(fullPath);
					continue;
				}

				inputs.Add(fullPath);
			}

			if (!job.Config.Recursive)
				return;

			foreach (var subdirectory in Directory.EnumerateDirectories(
						 directory,
						 "*",
						 SearchOption.TopDirectoryOnly))
			{
				var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(subdirectory));
				if (excludedDirectory is not null
					&& PathUtil.IsUnderOrEqual(fullPath, excludedDirectory))
				{
					continue;
				}

				if (governedDirectories.Contains(fullPath))
					continue;

				AddDirectory(fullPath);
			}
		}

		AddDirectory(job.ConfigDirectory);
		inputs.Sort(StringComparer.FromComparison(PathUtil.Comparison));

		if (skipped.Count > 0)
		{
			Console.Error.WriteLine(
				$"note: {RelativeDisplay(job.ConfigPath, job.SourceDirectory)}: " +
				$"skipping {skipped.Count} png file(s) generated by a previous run.");
			foreach (var path in skipped)
				Console.Error.WriteLine($"  {path}");
		}

		return inputs;
	}

	private static void EnsureOutputDoesNotOverwriteInputs(
		List<string> inputs,
		List<Page> pages,
		OutputTarget target)
	{
		var inputPaths = new HashSet<string>(inputs, StringComparer.FromComparison(PathUtil.Comparison));

		for (var index = 0; index < pages.Count; index++)
		{
			var pagePath = Path.GetFullPath(target.PagePath(index));
			if (inputPaths.Contains(pagePath))
			{
				throw new ToolException(
					$"Output page '{pagePath}' is also an input png. Remove or rename it, " +
					"or choose a different target.");
			}
		}
	}

	private static List<Sprite> CreateSprites(List<string> files, string sourceDirectory)
	{
		var sprites = new List<Sprite>(files.Count);
		var ids = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var file in files)
		{
			var relativePath = Path.GetRelativePath(sourceDirectory, file);
			var id = relativePath[..^Path.GetExtension(relativePath).Length].Replace('\\', '/');
			if (id.Length == 0)
				id = "sprite";

			if (id.Contains('#'))
			{
				var sanitized = id.Replace('#', '_');
				Console.Error.WriteLine(
					$"warning: sprite id '{id}' contains '#', which separates the texture key " +
					$"in the runtime; using '{sanitized}'.");
				id = sanitized;
			}

			if (ids.TryGetValue(id, out var existing))
			{
				throw new ToolException(
					$"Sprite id '{id}' would be produced by both '{existing}' and '{file}'. " +
					"Rename one of the files.");
			}

			ids.Add(id, file);

			var (width, height) = ReadImageSize(file);
			sprites.Add(new Sprite(file, id, width, height));
		}

		return sprites;
	}

	private static (int Width, int Height) ReadImageSize(string path)
	{
		try
		{
			using var stream = File.OpenRead(path);
			var info = Image.Identify(stream) ?? throw new ToolException($"'{path}' is not a supported image.");
			if (info.Width <= 0 || info.Height <= 0)
				throw new ToolException($"'{path}' has an invalid size {info.Width}x{info.Height}.");

			return (info.Width, info.Height);
		}
		catch (ToolException)
		{
			throw;
		}
		catch (Exception exception)
		{
			throw new ToolException($"Cannot read '{path}' as an image: {exception.Message}");
		}
	}

	private static void PrintUsage(TextWriter writer)
	{
		writer.WriteLine("""
			Usage: dotnet run --file tools/atlas/MergeAtlas.cs -- <source-folder> <target-folder>

			Recursively finds atlas.toml files under <source-folder>. Each one configures
			how the png files in its own folder are packed, and the generated .atlas and
			png pages are written under <target-folder> at the same relative path.

			atlas.toml options:
			  name      = "name"   Atlas file stem. Defaults to the folder name.
			                       The output is <target>/<dir>/<name>.atlas with pages
			                       <name>.png, <name>_1.png, ...
			  page_size = 2048     Page edge in pixels the packer may use (16..4096).
			                       Pages are shrunk to what they actually use, so the
			                       size is a ceiling. OpenGL ES 3.0 only guarantees
			                       2048; keep the default when targeting mobile.
			  recursive = false    Include png files from subfolders. Subfolders that
			                       contain their own atlas.toml are always skipped.

			Sprite ids are the png paths relative to the atlas.toml folder without the
			.png extension, using '/' for sub-directories. When an output atlas already
			exists, png files that look like its pages are skipped.

			-h, --help            Show this help.
			""");
	}
}

internal sealed class AtlasConfigDocument
{
	[TomlPropertyName("name")]
	public string? Name { get; set; }

	[TomlPropertyName("page_size")]
	public int? PageSize { get; set; }

	[TomlPropertyName("recursive")]
	public bool? Recursive { get; set; }

	[TomlExtensionData]
	public Dictionary<string, object>? ExtensionData { get; set; }
}

internal sealed class AtlasConfig(string name, int pageSize, bool recursive)
{

	public string Name { get; } = name;
	public int PageSize { get; } = pageSize;
	public bool Recursive { get; } = recursive;
}

internal static class AtlasConfigLoader
{
	public const int DefaultPageSize = 2048;
	public const int MinimumPageSize = 16;
	public const int MaximumPageSize = 4096;

	private static readonly TomlSerializerOptions _options = new()
	{
		PropertyNameCaseInsensitive = true,
	};

	public static AtlasConfig Load(string configPath, string configDirectory)
	{
		string text;

		try
		{
			text = File.ReadAllText(configPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new ToolException($"Cannot read the config: {exception.Message}");
		}

		AtlasConfigDocument? document;

		try
		{
			document = TomlSerializer.Deserialize<AtlasConfigDocument>(text, _options);
		}
		catch (TomlException exception)
		{
			throw new ToolException($"Invalid atlas.toml: {exception.Message}");
		}

		if (document is null)
			throw new ToolException("The atlas.toml is empty.");

		if (document.ExtensionData is { Count: > 0 } extensionData)
		{
			var keys = extensionData.Keys
				.OrderBy(static key => key, StringComparer.Ordinal)
				.Select(static key => $"'{key}'");

			throw new ToolException(
				$"Unsupported option(s) {string.Join(", ", keys)}. " +
				"Supported options are 'name', 'page_size', and 'recursive'.");
		}

		var pageSize = document.PageSize ?? DefaultPageSize;
		if (pageSize < MinimumPageSize || pageSize > MaximumPageSize)
		{
			throw new ToolException(
				$"page_size must be an integer from {MinimumPageSize} to {MaximumPageSize}, " +
				$"but is {pageSize}.");
		}

		return new AtlasConfig(
			ResolveName(document.Name, configDirectory),
			pageSize,
			document.Recursive ?? false);
	}

	private static string ResolveName(string? configuredName, string configDirectory)
	{
		string name;

		if (configuredName is null)
		{
			name = Path.GetFileName(configDirectory);
		}
		else
		{
			name = configuredName.Trim();
			if (name.Length == 0)
				throw new ToolException("name must not be empty; omit it to use the folder name.");
		}

		if (name.EndsWith(".atlas", StringComparison.OrdinalIgnoreCase))
			name = name[..^".atlas".Length].TrimEnd();

		if (name.Length == 0)
			throw new ToolException("name must not be empty after removing the .atlas suffix.");
		if (name is "." or "..")
			throw new ToolException($"name '{name}' is not a valid file name.");
		if (name.EndsWith(' ') || name.EndsWith('.'))
			throw new ToolException($"name '{name}' must not end with a space or a dot.");
		if (name.Contains('#'))
			throw new ToolException("name must not contain '#', which the atlas key format reserves.");
		if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
			|| name.Contains('/')
			|| name.Contains('\\'))
		{
			throw new ToolException(
				$"name '{name}' contains characters that are not valid in a file name.");
		}

		return name;
	}
}

internal sealed class AtlasJob
{
	private AtlasJob(
		string configPath,
		string sourceDirectory,
		string configDirectory,
		AtlasConfig config,
		OutputTarget target)
	{
		ConfigPath = configPath;
		SourceDirectory = sourceDirectory;
		ConfigDirectory = configDirectory;
		Config = config;
		Target = target;
	}

	public string ConfigPath { get; }
	public string SourceDirectory { get; }
	public string ConfigDirectory { get; }
	public AtlasConfig Config { get; }
	public OutputTarget Target { get; }

	public static AtlasJob Load(string configPath, string sourceDirectory, string targetDirectory)
	{
		var fullConfigPath = Path.GetFullPath(configPath);
		var configDirectory = Path.TrimEndingDirectorySeparator(
			Path.GetFullPath(Path.GetDirectoryName(fullConfigPath)!));
		var config = AtlasConfigLoader.Load(fullConfigPath, configDirectory);

		var relativeDirectory = Path.GetRelativePath(sourceDirectory, configDirectory);
		if (relativeDirectory == ".")
			relativeDirectory = string.Empty;
		if (Path.IsPathRooted(relativeDirectory))
		{
			throw new ToolException(
				$"The config directory '{configDirectory}' is not under '{sourceDirectory}'.");
		}

		var outputDirectory = relativeDirectory.Length == 0
			? targetDirectory
			: Path.TrimEndingDirectorySeparator(
				Path.GetFullPath(Path.Combine(targetDirectory, relativeDirectory)));
		var target = OutputTarget.Resolve(outputDirectory, config.Name);

		if (target.AtlasPath.Contains('#'))
		{
			throw new ToolException(
				"The output atlas path contains '#', which the atlas key format reserves.");
		}

		return new AtlasJob(fullConfigPath, sourceDirectory, configDirectory, config, target);
	}
}

internal sealed class CommandLineOptions
{
	private CommandLineOptions(string sourceDirectory, string targetDirectory)
	{
		SourceDirectory = sourceDirectory;
		TargetDirectory = targetDirectory;
	}

	public string SourceDirectory { get; }
	public string TargetDirectory { get; }

	public static CommandLineOptions Parse(string[] args)
	{
		var positional = new List<string>();

		foreach (var argument in args)
		{
			if (argument.StartsWith('-'))
			{
				throw new UsageException($"Unknown option '{argument}'.");
			}

			positional.Add(argument);
		}

		if (positional.Count != 2)
			throw new UsageException("Expected a source folder and a target folder.");

		return new CommandLineOptions(positional[0], positional[1]);
	}
}

internal sealed class OutputTarget
{
	private OutputTarget(string atlasPath, string pageDirectory, string pageStem)
	{
		AtlasPath = atlasPath;
		PageDirectory = pageDirectory;
		PageStem = pageStem;
	}

	public string AtlasPath { get; }
	public string PageDirectory { get; }
	public string PageStem { get; }

	public static OutputTarget Resolve(string outputDirectory, string pageStem)
	{
		if (string.IsNullOrWhiteSpace(outputDirectory))
			throw new ToolException("An output directory is required.");
		if (string.IsNullOrWhiteSpace(pageStem))
			throw new ToolException("An output atlas name is required.");

		var pageDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
		var atlasPath = Path.Combine(pageDirectory, pageStem + ".atlas");

		return new OutputTarget(atlasPath, pageDirectory, pageStem);
	}

	public string PagePath(int index)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		return Path.Combine(PageDirectory, PageFileName(index));
	}

	public string PageFileName(int index)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		return index == 0
			? PageStem + ".png"
			: PageStem + "_" + index.ToString(CultureInfo.InvariantCulture) + ".png";
	}

	public bool LooksLikeGeneratedPage(string fullPath)
	{
		if (!File.Exists(AtlasPath))
			return false;

		var directory = Path.GetDirectoryName(fullPath);
		if (directory is null || !PathUtil.AreEqual(directory, PageDirectory))
			return false;

		var fileName = Path.GetFileName(fullPath);
		if (!fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
			return false;

		var stem = fileName[..^4];
		if (PathUtil.AreEqual(stem, PageStem))
			return true;

		if (!stem.StartsWith(PageStem + "_", PathUtil.Comparison))
			return false;

		var suffix = stem[(PageStem.Length + 1)..];
		return suffix.Length > 0 && suffix.All(static character => character is >= '0' and <= '9');
	}
}

internal static class PathUtil
{
	public static StringComparison Comparison { get; } =
		OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

	public static bool AreEqual(string? left, string? right)
		=> string.Equals(left, right, Comparison);

	public static bool IsUnderOrEqual(string path, string directory)
	{
		var relative = Path.GetRelativePath(
			Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)),
			Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));

		if (relative == ".")
			return true;
		if (Path.IsPathRooted(relative))
			return false;

		return relative != ".."
			&& !relative.StartsWith(".." + Path.DirectorySeparatorChar, Comparison)
			&& !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, Comparison);
	}
}

internal sealed class Sprite(string sourcePath, string id, int width, int height)
{

	public string SourcePath { get; } = sourcePath;
	public string Id { get; } = id;
	public int Width { get; } = width;
	public int Height { get; } = height;
	public int Page { get; set; }
	public int X { get; set; }
	public int Y { get; set; }
}

internal sealed class Page(int index, int size)
{

	public int Index { get; } = index;
	public int Size { get; } = size;
	public int Width { get; private set; } = size;
	public int Height { get; private set; } = size;
	public Skyline Skyline { get; } = new(size);
	public List<Sprite> Sprites { get; } = [];

	public void ShrinkToFit()
	{
		var width = 0;
		var height = 0;

		foreach (var sprite in Sprites)
		{
			width = Math.Max(width, sprite.X + sprite.Width);
			height = Math.Max(height, sprite.Y + sprite.Height);
		}

		Width = Math.Clamp(width, 1, Size);
		Height = Math.Clamp(height, 1, Size);
	}
}

internal static class AtlasPacker
{
	public static List<Page> Pack(List<Sprite> sprites, int pageSize)
	{
		foreach (var sprite in sprites)
		{
			if (sprite.Width <= 0 || sprite.Height <= 0)
			{
				throw new ToolException(
					$"Sprite '{sprite.SourcePath}' has an invalid size " +
					$"{sprite.Width}x{sprite.Height}.");
			}

			if (sprite.Width > pageSize || sprite.Height > pageSize)
			{
				throw new ToolException(
					$"Sprite '{sprite.SourcePath}' is {sprite.Width}x{sprite.Height}, which " +
					$"does not fit on a {pageSize}x{pageSize} page.");
			}
		}

		var ordered = sprites
			.OrderByDescending(static sprite => sprite.Height)
			.ThenByDescending(static sprite => sprite.Width)
			.ThenBy(static sprite => sprite.Id, StringComparer.Ordinal)
			.ToList();

		var pages = new List<Page>();

		outer: foreach (var sprite in ordered)
		{

			foreach (var page in pages)
			{
				if (!page.Skyline.TryFindPosition(sprite.Width, sprite.Height, out var x, out var y))
					continue;

				page.Skyline.Commit(x, y, sprite.Width, sprite.Height);
				Place(page, sprite, x, y);
				continue outer;
			}

			var newPage = new Page(pages.Count, pageSize);
			if (!newPage.Skyline.TryFindPosition(sprite.Width, sprite.Height, out var newX, out var newY))
			{
				throw new ToolException(
					$"Internal error: '{sprite.SourcePath}' does not fit on an empty page.");
			}

			newPage.Skyline.Commit(newX, newY, sprite.Width, sprite.Height);
			Place(newPage, sprite, newX, newY);
			pages.Add(newPage);
		}

		foreach (var page in pages) page.ShrinkToFit();

		return pages;
	}

	private static void Place(Page page, Sprite sprite, int x, int y)
	{
		sprite.Page = page.Index;
		sprite.X = x;
		sprite.Y = y;
		page.Sprites.Add(sprite);
	}
}

internal sealed class Skyline
{
	private readonly int _size;
	private readonly List<Segment> _segments = [];

	public Skyline(int size)
	{
		_size = size;
		_segments.Add(new Segment(0, size, 0));
	}

	public bool TryFindPosition(int width, int height, out int x, out int y)
	{
		var bestX = -1;
		var bestY = int.MaxValue;

		foreach (var candidate in _segments)
		{
			if (candidate.X + width > _size)
				continue;

			var ceiling = 0;

			foreach (var segment in _segments)
			{
				if (segment.End <= candidate.X)
					continue;
				if (segment.X >= candidate.X + width)
					break;
				if (segment.Y > ceiling)
					ceiling = segment.Y;
			}

			if (ceiling + height > _size)
				continue;

			if (ceiling < bestY || (ceiling == bestY && candidate.X < bestX))
			{
				bestY = ceiling;
				bestX = candidate.X;
			}
		}

		if (bestX < 0)
		{
			x = 0;
			y = 0;
			return false;
		}

		x = bestX;
		y = bestY;
		return true;
	}

	public void Commit(int x, int y, int width, int height)
	{
		var end = x + width;
		var top = y + height;
		var updated = new List<Segment>(_segments.Count + 2);

		var index = 0;
		while (index < _segments.Count && _segments[index].End <= x)
		{
			updated.Add(_segments[index]);
			index++;
		}

		if (index < _segments.Count && _segments[index].X < x)
		{
			var segment = _segments[index];
			updated.Add(new Segment(segment.X, x - segment.X, segment.Y));
		}

		updated.Add(new Segment(x, width, top));

		while (index < _segments.Count && _segments[index].X < end)
		{
			var segment = _segments[index];
			if (segment.End > end)
				updated.Add(new Segment(end, segment.End - end, segment.Y));

			index++;
		}

		while (index < _segments.Count)
		{
			updated.Add(_segments[index]);
			index++;
		}

		Merge(updated);

		_segments.Clear();
		_segments.AddRange(updated);
	}

	private static void Merge(List<Segment> segments)
	{
		var writeIndex = 0;

		for (var readIndex = 0; readIndex < segments.Count; readIndex++)
		{
			var segment = segments[readIndex];
			if (segment.Width <= 0)
				continue;

			if (writeIndex > 0 && segments[writeIndex - 1].Y == segment.Y)
			{
				var previous = segments[writeIndex - 1];
				segments[writeIndex - 1] =
					new Segment(previous.X, previous.Width + segment.Width, previous.Y);
			}
			else
			{
				segments[writeIndex] = segment;
				writeIndex++;
			}
		}

		if (writeIndex < segments.Count)
			segments.RemoveRange(writeIndex, segments.Count - writeIndex);
	}

	private readonly record struct Segment(int X, int Width, int Y)
	{
		public int End => X + Width;
	}
}

internal static class AtlasTextWriter
{
	private const string Header = "# Generated by tools/atlas/MergeAtlas.cs; do not edit by hand.";

	public static string Build(List<Sprite> sprites, List<Page> pages, OutputTarget target)
	{
		var builder = new StringBuilder();
		builder.AppendLine(Header);

		if (pages.Count > 1)
		{
			builder.Append("pages = [");

			for (var index = 0; index < pages.Count; index++)
			{
				if (index > 0)
					builder.Append(", ");

				builder.Append('"').Append(Escape(target.PageFileName(index))).Append('"');
			}

			builder.AppendLine("]");
		}

		builder.AppendLine();

		var ordered = sprites
			.OrderBy(static sprite => sprite.Page)
			.ThenBy(static sprite => sprite.Id, StringComparer.Ordinal)
			.ToList();

		for (var index = 0; index < ordered.Count; index++)
		{
			if (index > 0)
				builder.AppendLine();

			var sprite = ordered[index];
			builder.AppendLine("[[sprite]]");
			builder.Append("id = \"").Append(Escape(sprite.Id)).AppendLine("\"");

			if (sprite.Page != 0)
				builder.Append("page = ").Append(Format(sprite.Page)).AppendLine();

			builder.Append("x = ").Append(Format(sprite.X)).AppendLine();
			builder.Append("y = ").Append(Format(sprite.Y)).AppendLine();
			builder.Append("width = ").Append(Format(sprite.Width)).AppendLine();
			builder.Append("height = ").Append(Format(sprite.Height)).AppendLine();
		}

		return builder.ToString();
	}

	private static readonly TomlSerializerOptions ValidationOptions = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
	};

	public static void Validate(string atlasText, List<Sprite> sprites, List<Page> pages)
	{
		ValidationAtlas atlas;

		try
		{
			atlas = TomlSerializer.Deserialize<ValidationAtlas>(atlasText, ValidationOptions)
			        ?? throw new InvalidDataException("the atlas does not describe any sprite");
		}
		catch (Exception exception)
		{
			throw new ToolException($"Generated atlas failed to parse: {exception.Message}");
		}

		var expectedPageCount = pages.Count > 1 ? pages.Count : 0;
		if (atlas.Pages.Count != expectedPageCount)
		{
			throw new ToolException(
				$"Generated atlas lists {atlas.Pages.Count} page(s); expected {expectedPageCount}.");
		}

		if (atlas.Sprites.Count != sprites.Count)
		{
			throw new ToolException(
				$"Generated atlas has {atlas.Sprites.Count} sprite(s); expected {sprites.Count}.");
		}

		var seenIds = new HashSet<string>(StringComparer.Ordinal);

		foreach (var sprite in atlas.Sprites)
		{
			if (!seenIds.Add(sprite.Id))
				throw new ToolException($"Generated atlas contains sprite id '{sprite.Id}' twice.");

			if (sprite.Page < 0 || sprite.Page >= pages.Count)
			{
				throw new ToolException(
					$"Sprite '{sprite.Id}' uses page {sprite.Page}, which is outside " +
					$"0..{pages.Count - 1}.");
			}

			var page = pages[sprite.Page];

			if (sprite.Width <= 0
				|| sprite.Height <= 0
				|| sprite.X < 0
				|| sprite.Y < 0
				|| sprite.X + sprite.Width > page.Width
				|| sprite.Y + sprite.Height > page.Height)
			{
				throw new ToolException(
					$"Sprite '{sprite.Id}' has an invalid rectangle " +
					$"({sprite.X}, {sprite.Y}, {sprite.Width}, {sprite.Height}).");
			}
		}

		foreach (var group in atlas.Sprites.GroupBy(static sprite => sprite.Page))
		{
			var pageSprites = group.ToArray();

			for (var left = 0; left < pageSprites.Length; left++)
			{
				for (var right = left + 1; right < pageSprites.Length; right++)
				{
					if (Overlaps(pageSprites[left], pageSprites[right]))
					{
						throw new ToolException(
							$"Sprites '{pageSprites[left].Id}' and '{pageSprites[right].Id}' " +
							$"overlap on page {pageSprites[left].Page}.");
					}
				}
			}
		}
	}

	private static bool Overlaps(ValidationSprite left, ValidationSprite right)
		=> left.X < right.X + right.Width
		   && right.X < left.X + left.Width
		   && left.Y < right.Y + right.Height
		   && right.Y < left.Y + left.Height;

	// Mirrors EdgeOfPlain.Core.Framework.Resources.TextureAtlas. The tool intentionally does not
	// reference the Core project: it runs from Core's own pre-build step, and a project reference
	// would make that build recursively build itself.
	private sealed class ValidationAtlas
	{
		[TomlPropertyName("pages")]
		public List<string> Pages { get; set; } = [];

		[TomlRequired]
		[TomlPropertyName("sprite")]
		public List<ValidationSprite> Sprites { get; set; } = [];
	}

	private sealed class ValidationSprite
	{
		[TomlRequired]
		public string Id { get; set; } = string.Empty;

		[TomlRequired]
		public int X { get; set; }

		[TomlRequired]
		public int Y { get; set; }

		[TomlRequired]
		public int Width { get; set; }

		[TomlRequired]
		public int Height { get; set; }

		[TomlPropertyName("page")]
		public int Page { get; set; }
	}

	public static void Write(string path, string text)
	{
		var directory = Path.GetDirectoryName(path);
		if (!string.IsNullOrEmpty(directory))
			Directory.CreateDirectory(directory);

		var temporaryPath = path + ".tmp";

		try
		{
			File.WriteAllText(temporaryPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			File.Move(temporaryPath, path, overwrite: true);
		}
		finally
		{
			FileUtil.TryDelete(temporaryPath);
		}
	}

	private static string Format(int value)
		=> value.ToString(CultureInfo.InvariantCulture);

	private static string Escape(string value)
	{
		var builder = new StringBuilder(value.Length);

		foreach (var character in value)
		{
			switch (character)
			{
				case '\\':
					builder.Append("\\\\");
					break;
				case '"':
					builder.Append("\\\"");
					break;
				case '\b':
					builder.Append("\\b");
					break;
				case '\t':
					builder.Append("\\t");
					break;
				case '\n':
					builder.Append("\\n");
					break;
				case '\f':
					builder.Append("\\f");
					break;
				case '\r':
					builder.Append("\\r");
					break;
				default:
					if (character < 0x20 || character == 0x7F)
						builder.Append("\\u").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
					else
						builder.Append(character);

					break;
			}
		}

		return builder.ToString();
	}
}

internal static class PngPageWriter
{
	public static void Write(List<Page> pages, OutputTarget target)
	{
		Directory.CreateDirectory(target.PageDirectory);

		foreach (var page in pages)
		{
			var path = target.PagePath(page.Index);
			WritePage(page, path);
			Console.WriteLine(
				$"  page {page.Index}: {path} " +
				$"({page.Width}x{page.Height}, {page.Sprites.Count} sprite(s))");
		}
	}

	private static void WritePage(Page page, string path)
	{
		using var pageImage = new Image<Rgba32>(page.Width, page.Height);

		foreach (var sprite in page.Sprites)
		{
			using var spriteImage = Image.Load<Rgba32>(sprite.SourcePath);

			if (spriteImage.Width != sprite.Width || spriteImage.Height != sprite.Height)
			{
				throw new ToolException(
					$"'{sprite.SourcePath}' changed while packing (expected " +
					$"{sprite.Width}x{sprite.Height}, found {spriteImage.Width}x{spriteImage.Height}).");
			}

			spriteImage.ProcessPixelRows(pageImage, (source, destination) =>
			{
				for (var row = 0; row < source.Height; row++)
					source.GetRowSpan(row)
						.CopyTo(destination.GetRowSpan(sprite.Y + row).Slice(sprite.X));
			});
		}

		var temporaryPath = path + ".tmp";

		try
		{
			pageImage.SaveAsPng(temporaryPath);
			File.Move(temporaryPath, path, overwrite: true);
		}
		finally
		{
			FileUtil.TryDelete(temporaryPath);
		}
	}
}

internal static class FileUtil
{
	public static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
				File.Delete(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
		}
	}
}

internal sealed class UsageException(string message) : Exception(message);

internal sealed class ToolException(string message) : Exception(message);
