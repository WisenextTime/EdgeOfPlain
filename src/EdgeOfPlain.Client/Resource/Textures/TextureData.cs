using System;
using System.Drawing;
using System.Numerics;
using SFML.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Resource.Textures;

public sealed class TextureData
{
	internal TextureData(UPath key, string spriteId, UPath texturePath, Rectangle source, RectangleF uv)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(spriteId);

		if (texturePath.IsNull || texturePath.IsEmpty)
			throw new ArgumentException("A texture path is required.", nameof(texturePath));

		if (key.IsNull || key.IsEmpty)
			throw new ArgumentException("A texture key is required.", nameof(key));

		Key = key;
		SpriteId = spriteId;
		TexturePath = texturePath;
		Source = source;
		Uv = uv;
	}

	public TextureData(string spriteId, UPath texturePath, Rectangle source, RectangleF uv)
		: this(MakeKey(texturePath, spriteId), spriteId, texturePath, source, uv)
	{
	}

	public UPath Key { get; }

	public string SpriteId { get; }

	public UPath TexturePath { get; }

	public Rectangle Source { get; }

	public RectangleF Uv { get; }

	public Vector2 Size => new(Source.Width, Source.Height);

	public Texture Texture => ClientAssetsManager.Get<Texture>(TexturePath);

	public static UPath MakeKey(UPath texturePath, string spriteId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(spriteId);

		return new UPath($"{texturePath.FullName}#{spriteId}");
	}

	public static UPath NormalizeKey(UPath key)
	{
		if (key.IsNull || key.IsEmpty) return key;

		var full = key.FullName;
		var hash = full.IndexOf('#');
		var path = hash < 0 ? full : full[..hash];
		var spriteId = hash < 0 ? "main" : full[(hash + 1)..];

		if (spriteId.Length == 0) spriteId = "main";
		if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) path = path[..^4];

		return new UPath($"{path}#{spriteId}");
	}
}
