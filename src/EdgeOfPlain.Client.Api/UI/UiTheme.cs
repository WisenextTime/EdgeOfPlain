using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Framework.Graphics;
using Tomlyn.Serialization;
using Zio;

namespace EdgeOfPlain.Client.Api.UI;

public class UiTheme
{
	private const int MaxInheritanceDepth = 64;

	private Dictionary<string, string> _textures = new(StringComparer.OrdinalIgnoreCase);
	private Dictionary<string, ColorF> _colors = new(StringComparer.OrdinalIgnoreCase);
	private Dictionary<string, NineSlice> _nineSlices = new(StringComparer.OrdinalIgnoreCase);
	private Dictionary<string, float> _numbers = new(StringComparer.OrdinalIgnoreCase);
	private Dictionary<string, string> _strings = new(StringComparer.OrdinalIgnoreCase);

	public string BasePath { get; set; } = "/";

	public string? Extends { get; set; }

	public Dictionary<string, string> Textures
	{
		get => _textures;
		set => _textures = CopyCaseInsensitive(value);
	}

	public Dictionary<string, ColorF> Colors
	{
		get => _colors;
		set => _colors = CopyCaseInsensitive(value);
	}

	public Dictionary<string, NineSlice> NineSlices
	{
		get => _nineSlices;
		set => _nineSlices = CopyCaseInsensitive(value);
	}

	public Dictionary<string, float> Numbers
	{
		get => _numbers;
		set => _numbers = CopyCaseInsensitive(value);
	}

	public Dictionary<string, string> Strings
	{
		get => _strings;
		set => _strings = CopyCaseInsensitive(value);
	}

	[TomlIgnore]
	public UiTheme? Parent { get; set; }

	public UPath ResolvePath(string? path)
		=> string.IsNullOrWhiteSpace(path)
			? UPath.Empty
			: path.StartsWith('/')
				? new UPath(path)
				: new UPath(BasePath + path);

	public bool TryGetTexture(string key, out UPath texture)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		UiTheme? current = this;
		HashSet<UiTheme>? visited = null;
		var depth = 0;

		while (current is not null && depth < MaxInheritanceDepth)
		{
			if (depth > 4)
			{
				visited ??= new HashSet<UiTheme>(ReferenceEqualityComparer.Instance);
				if (!visited.Add(current)) break;
			}

			if (current._textures.TryGetValue(key, out var raw))
			{
				texture = current.ResolvePath(raw);
				return texture is { IsNull: false, IsEmpty: false };
			}

			current = current.Parent;
			depth++;
		}

		texture = UPath.Empty;
		return false;
	}

	public UPath GetTexture(string key) => TryGetTexture(key, out var texture) ? texture : UPath.Empty;

	public bool TryGetRawTexture(string key, out string rawPath)
		=> TryLookup(static t => t._textures, key, out rawPath!);

	public bool TryGetNineSlice(string key, out NineSlice nineSlice)
		=> TryLookup(static t => t._nineSlices, key, out nineSlice);

	public NineSlice? GetNineSlice(string key)
		=> TryGetNineSlice(key, out var nineSlice) ? nineSlice : null;

	public bool TryGetSprite(string key, out UPath texture, out NineSlice? nineSlice)
		=> TryGetSprite(key, key, out texture, out nineSlice);

	public bool TryGetSprite(string textureKey, string nineSliceKey, out UPath texture, out NineSlice? nineSlice)
	{
		if (TryGetTexture(textureKey, out texture))
		{
			nineSlice = GetNineSlice(nineSliceKey);
			return true;
		}

		nineSlice = null;
		return false;
	}

	public bool TryGetColor(string key, out ColorF color)
		=> TryLookup(static t => t._colors, key, out color);

	public ColorF GetColor(string key, ColorF fallback = default)
		=> TryGetColor(key, out var color) ? color : fallback;

	public bool TryGetNumber(string key, out float value)
		=> TryLookup(static t => t._numbers, key, out value);

	public float GetNumber(string key, float fallback = 0f)
		=> TryGetNumber(key, out var value) ? value : fallback;

	public bool TryGetString(string key, out string value)
		=> TryLookup(static t => t._strings, key, out value!);

	public string GetString(string key, string fallback = "")
		=> TryGetString(key, out var value) ? value : fallback;

	public UiTheme SetTexture(string key, string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		_textures[key] = path;
		return this;
	}

	public UiTheme SetColor(string key, ColorF color)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		_colors[key] = color;
		return this;
	}

	public UiTheme SetNineSlice(string key, NineSlice slice)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		_nineSlices[key] = slice;
		return this;
	}

	public UiTheme SetNumber(string key, float value)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		_numbers[key] = value;
		return this;
	}

	public UiTheme SetString(string key, string value)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		_strings[key] = value;
		return this;
	}

	private bool TryLookup<T>(Func<UiTheme, Dictionary<string, T>> tableSelector, string key, out T value)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		UiTheme? current = this;
		HashSet<UiTheme>? visited = null;
		var depth = 0;

		while (current is not null && depth < MaxInheritanceDepth)
		{
			if (depth > 4)
			{
				visited ??= new HashSet<UiTheme>(ReferenceEqualityComparer.Instance);
				if (!visited.Add(current)) break;
			}

			if (tableSelector(current).TryGetValue(key, out value!))
				return true;

			current = current.Parent;
			depth++;
		}

		value = default!;
		return false;
	}

	private static Dictionary<string, T> CopyCaseInsensitive<T>(Dictionary<string, T>? source)
	{
		var copy = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
		if (source is null) return copy;

		foreach (var (key, value) in source)
			copy[key] = value;

		return copy;
	}
}
