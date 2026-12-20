using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Mods;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Client.Resource.Textures;

public static class TextureLoader
{
	public const string DirectoryName = "Textures";

	public static bool Register(
		ModResourcePipeline pipeline,
		FileMountTable files,
		AssetReader assets,
		ClientAssetCatalog catalog)
		=> pipeline.TryRegister(DirectoryName, directory => Load(directory, files, assets, catalog));

	public static void Load(
		ModResourceDirectory directory,
		FileMountTable files,
		AssetReader assets,
		ClientAssetCatalog catalog)
		=> LoadAtlases(directory, files, assets, catalog);

	private static void LoadAtlases(
		ModResourceDirectory directory,
		FileMountTable files,
		AssetReader assets,
		ClientAssetCatalog catalog)
	{
		var images = new Dictionary<UPath, UPath>(UPathComparer.OrdinalIgnoreCase);
		foreach (var file in directory.Files)
			if (HasExtension(file, ".png"))
				images[WithoutExtension(file)] = file;

		if (images.Count == 0)
		{
			var atlasCount = 0;
			foreach (var file in directory.Files)
				if (HasExtension(file, ".atlas"))
					atlasCount++;

			if (atlasCount > 0)
				LogUtils.Logger(typeof(TextureLoader)).LogWarning(
					"Directory '{DirectoryPath}' contains {AtlasCount} texture atlas(es) but no png images; the atlases were skipped.",
					directory.Path, atlasCount);

			return;
		}

		var used = new HashSet<UPath>(UPathComparer.OrdinalIgnoreCase);

		foreach (var file in directory.Files)
		{
			if (!HasExtension(file, ".atlas")) continue;

			try
			{
				LoadAtlas(file, images, used, files, assets, catalog);
			}
			catch(Exception e)
			{
				LogUtils.Logger(typeof(TextureLoader))
					.LogError("Failed to load texture atlas '{File}': {EMessage}", file, e.Message);
			}
		}

		foreach (var image in images.Values)
		{
			if (used.Contains(image)) continue;

			try
			{
				RegisterWholeImage(image, files, catalog);
			}
			catch(Exception e)
			{
				LogUtils.Logger(typeof(TextureLoader))
					.LogError("Failed to register texture '{File}': {EMessage}", image, e.Message);
			}
		}
	}

	private static void LoadAtlas(
		UPath atlasPath,
		Dictionary<UPath, UPath> images,
		HashSet<UPath> used,
		FileMountTable files,
		AssetReader assets,
		ClientAssetCatalog catalog)
	{
		var atlas = assets.Load<TextureAtlas>(atlasPath);
		var pages = ResolvePages(atlasPath, atlas, images);

		if (pages.Count == 0) return;

		used.UnionWith(pages);

		var sizes = new List<(int Width, int Height)>(pages.Count);

		foreach (var page in pages)
		{
			var size = ReadPngSize(page, files);
			if (size.Width <= 0 || size.Height <= 0)
				throw new InvalidDataException($"'{page}' has an invalid size");

			sizes.Add(size);
		}

		var keyBase = WithoutExtension(atlasPath);

		foreach (var sprite in atlas.Sprites)
		{
			if (sprite.Page < 0 || sprite.Page >= pages.Count)
			{
				LogUtils.Logger(typeof(TextureLoader)).LogError(
					"Sprite '{SpriteId}' in atlas '{File}' references page {Page}, but the atlas has {PageCount} page(s).",
					sprite.Id, atlasPath, sprite.Page, pages.Count);
				continue;
			}

			var texturePath = pages[sprite.Page];
			var (width, height) = sizes[sprite.Page];

			if (sprite.Width <= 0 || sprite.Height <= 0 || sprite.X < 0 || sprite.Y < 0 ||
			    sprite.X + sprite.Width > width || sprite.Y + sprite.Height > height)
			{
				LogUtils.Logger(typeof(TextureLoader)).LogError(
					"Sprite '{SpriteId}' in atlas '{File}' does not fit inside page '{Page}'.",
					sprite.Id, atlasPath, texturePath);
				continue;
			}

			var source = new Rectangle(sprite.X, sprite.Y, sprite.Width, sprite.Height);
			var uv = new RectangleF(
				sprite.X / (float)width,
				sprite.Y / (float)height,
				sprite.Width / (float)width,
				sprite.Height / (float)height);
			var key = TextureData.MakeKey(keyBase, sprite.Id);

			used.Add(texturePath);

			catalog.Add(key, new TextureData(key, sprite.Id, texturePath, source, uv));
		}
	}

	private static List<UPath> ResolvePages(UPath atlasPath, TextureAtlas atlas, Dictionary<UPath, UPath> images)
	{
		var pages = new List<UPath>();

		if (atlas.Pages.Count > 0)
		{
			var basePath = atlasPath.GetDirectory();

			foreach (var page in atlas.Pages)
			{
				if (string.IsNullOrWhiteSpace(page))
				{
					LogUtils.Logger(typeof(TextureLoader))
						.LogError("Atlas '{File}' contains an empty page name.", atlasPath);
					return [];
				}

				var pagePath = page[0] == '/' ? new UPath(page) : basePath / page;

				if (!images.TryGetValue(WithoutExtension(pagePath), out var image))
				{
					LogUtils.Logger(typeof(TextureLoader))
						.LogError("Atlas '{File}' references page '{Page}', which has no png image.", atlasPath, pagePath);
					return [];
				}

				pages.Add(image);
			}

			return pages;
		}

		if (!images.TryGetValue(WithoutExtension(atlasPath), out var fallback))
		{
			LogUtils.Logger(typeof(TextureLoader))
				.LogError("Atlas '{File}' has no image with the same name in '{DirectoryPath}'.", atlasPath, atlasPath.GetDirectory());
			return [];
		}

		pages.Add(fallback);

		return pages;
	}

	private static void RegisterWholeImage(UPath texturePath, FileMountTable files, ClientAssetCatalog catalog)
	{
		var (width, height) = ReadPngSize(texturePath, files);
		if (width <= 0 || height <= 0)
			throw new InvalidDataException($"'{texturePath}' has an invalid size");

		var key = TextureData.MakeKey(WithoutExtension(texturePath), "main");

		catalog.Add(
			key,
			new TextureData(
				key,
				"main",
				texturePath,
				new Rectangle(0, 0, width, height),
				new RectangleF(0, 0, 1, 1)));
	}

	private static (int Width, int Height) ReadPngSize(UPath texturePath, FileMountTable files)
	{
		using var stream = files.Root.OpenReadShared(texturePath);

		Span<byte> header = stackalloc byte[24];
		stream.ReadExactly(header);

		ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
		if (!header[..8].SequenceEqual(signature))
			throw new InvalidDataException($"'{texturePath}' is not a png image");

		return (BinaryPrimitives.ReadInt32BigEndian(header[16..20]),
			BinaryPrimitives.ReadInt32BigEndian(header[20..24]));
	}

	private static bool HasExtension(UPath path, string extension)
		=> string.Equals(path.GetExtensionWithDot(), extension, StringComparison.OrdinalIgnoreCase);

	private static UPath WithoutExtension(UPath path)
		=> path.GetExtensionWithDot() is { Length: > 0 } extension
			? new UPath(path.FullName[..^extension.Length])
			: path;
}