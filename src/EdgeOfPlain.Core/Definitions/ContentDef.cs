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

	public string Id { get; } = id;

	[TomlIgnore]
	public ContentKey Key => new(SourceMod.Id, ContentTypeRegistry.Discriminator(GetType()), Id);

	[TomlIgnore]
	public string FullId => $"{SourceMod.Id}:{ContentTypeRegistry.Discriminator(GetType())}/{Id}";

	internal string SafeKey => _sourceMod is null ? Id : FullId;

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

		return normalized.StartsWith(FileIO.Assets.FullName + "/", StringComparison.Ordinal)
			? new UPath(normalized)
			: new UPath($"{FileIO.Assets.FullName}/{SourceMod.Id}/{normalized.TrimStart('/')}");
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
	public static void ResetOptions() => TomlynUtils.Refresh();

	public static TDef? Deserialize<TDef>(string toml) where TDef : ContentDef
		=> TomlSerializer.Deserialize<TDef>(toml, TomlynUtils.Options);

	public static string Serialize(ContentDef def) => TomlSerializer.Serialize(def, TomlynUtils.Options);
}