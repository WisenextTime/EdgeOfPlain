using System;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Mods;
using Tomlyn;
using Tomlyn.Serialization;
using Zio;

namespace EdgeOfPlain.Core.Definitions;

[TomlPolymorphic]
[method: TomlConstructor]
public abstract class ContentDef(string id) : IComparable<ContentDef>
{
	private ModInfo? _sourceMod;
	private ContentKey? _boundKey;

	public string Id { get; } = id;

	[TomlIgnore]
	public ContentKey Key => _boundKey ?? new(
		SourceMod.Id,
		SchemaRegistry.DiscriminatorOf(GetType()),
		Id);

	[TomlIgnore]
	public string FullId => Key.ToString();

	public string SafeKey => _boundKey?.ToString() ?? (_sourceMod is { } sourceMod
		? $"{sourceMod.Id}:{SchemaRegistry.DiscriminatorOf(GetType())}/{Id}"
		: Id);

	[TomlIgnore]
	public string LocalizationKey => _boundKey is { } key
		? key.LocalizationKey
		: _sourceMod is { } sourceMod
			? $"{sourceMod.Id}-{SchemaRegistry.DiscriminatorOf(GetType())}-{Id.Replace('/', '-')}"
			: $"{SchemaRegistry.DiscriminatorOf(GetType())}-{Id.Replace('/', '-')}";

	internal void BindKey(ContentKey key) => _boundKey = key;

	[TomlIgnore]
	public ModInfo SourceMod
	{
		get => _sourceMod ?? throw new InvalidOperationException(
			$"Content '{GetType().Name}({Id})' has no source mod assigned. " +
			$"It must be registered through the mod loading pipeline.");
		internal set => _sourceMod = value;
	}

	public int CompareTo(ContentDef? other) => string.Compare(FullId, other?.FullId, StringComparison.Ordinal);

	public UPath ResolveResourcePath(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		var normalized = path.Replace('\\', '/').Trim();

		if (normalized.Contains(":/", StringComparison.Ordinal))
			throw new ArgumentException(
				$"'{path}' uses a file system scheme; resource paths are absolute UPaths.", nameof(path));

		return normalized.StartsWith(FileMountTable.AssetsRoot + "/", StringComparison.Ordinal)
			? new UPath(normalized)
			: new UPath($"{FileMountTable.AssetsRoot}/{SourceMod.Id}/{normalized.TrimStart('/')}");
	}

	public override string ToString() => FullId;
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class ContentTypeNameAttribute(string name) : Attribute
{
	public string Name { get; } = name;
}

public static class ContentSerializer
{
	public static TDef? Deserialize<TDef>(string toml, SchemaRegistry schema) where TDef : ContentDef
	{
		ArgumentNullException.ThrowIfNull(schema);
		return TomlSerializer.Deserialize<TDef>(toml, schema.Options);
	}

	public static string Serialize(ContentDef def, SchemaRegistry schema)
	{
		ArgumentNullException.ThrowIfNull(schema);
		return TomlSerializer.Serialize(def, schema.Options);
	}
}