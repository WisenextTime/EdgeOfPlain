using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Serialization;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Core.Definitions;

public sealed class ContentStore
{
	private readonly SchemaRegistry _schema;
	private readonly Dictionary<ContentKey, ContentDef> _byKey = [];
	private readonly Dictionary<string, List<ContentKey>> _byLocalId = new(StringComparer.Ordinal);
	private FrozenDictionary<ContentKey, ContentDef>? _frozenByKey;
	private FrozenDictionary<string, ContentKey[]>? _frozenByLocalId;

	public ContentStore(SchemaRegistry schema)
	{
		_schema = schema ?? throw new ArgumentNullException(nameof(schema));
	}

	public SchemaRegistry Schema => _schema;

	public bool IsSealed => _frozenByKey is not null;

	public int Count => _frozenByKey?.Count ?? _byKey.Count;

	public IEnumerable<ContentKey> Keys
		=> _frozenByKey?.Keys ?? [.. _byKey.Keys];

	public void Add(ContentDef def)
	{
		ArgumentNullException.ThrowIfNull(def);
		ThrowIfSealed();

		var key = new ContentKey(def.SourceMod.Id, _schema.Discriminator(def.GetType()), def.Id);
		def.BindKey(key);

		if (!_byKey.TryAdd(key, def))
			throw new InvalidOperationException($"Content '{key}' is already registered");

		if (!_byLocalId.TryGetValue(key.LocalId, out var keys))
		{
			keys = [];
			_byLocalId.Add(key.LocalId, keys);
		}

		keys.Add(key);
	}

	public void Seal()
	{
		if (_frozenByKey is not null) return;

		_frozenByKey = _byKey.ToFrozenDictionary();
		_frozenByLocalId = _byLocalId.ToFrozenDictionary(
			pair => pair.Key,
			pair => pair.Value.ToArray(),
			StringComparer.Ordinal);

		LogUtils.Logger<ContentStore>().LogInformation(
			"Content store sealed: {Count} entries.", _frozenByKey.Count);
	}

	public bool TryRemove(ContentDef def)
	{
		ThrowIfSealed();
		ArgumentNullException.ThrowIfNull(def);

		var key = def.Key;

		if (!_byKey.Remove(key)) return false;

		if (_byLocalId.TryGetValue(key.LocalId, out var keys))
		{
			keys.Remove(key);

			if (keys.Count == 0) _byLocalId.Remove(key.LocalId);
		}

		return true;
	}

	public void Remove(ContentDef def)
	{
		ThrowIfSealed();

		if (!TryRemove(def)) throw new InvalidOperationException($"Content '{def.Key}' is not registered");
	}

	public ContentDef? Get(ContentKey key)
		=> _frozenByKey is not null
			? _frozenByKey.GetValueOrDefault(key)
			: _byKey.GetValueOrDefault(key);

	public TDef? Get<TDef>(ContentKey key) where TDef : ContentDef => Get(key) as TDef;

	public ContentDef? Get(string reference)
		=> TryResolve(reference, null, typeof(ContentDef), out var def) ? def : null;

	public ContentDef? Get(string reference, ContentDef source)
		=> TryResolve(reference, source, typeof(ContentDef), out var def) ? def : null;

	public TDef? Get<TDef>(string reference) where TDef : ContentDef
		=> TryResolve(reference, null, typeof(TDef), out var def) ? def as TDef : null;

	public TDef? Get<TDef>(string reference, ContentDef source) where TDef : ContentDef
		=> TryResolve(reference, source, typeof(TDef), out var def) ? def as TDef : null;

	public ContentDef Resolve(string reference)
		=> ResolveCore(reference, null, typeof(ContentDef));

	public ContentDef Resolve(string reference, ContentDef source)
		=> ResolveCore(reference, source, typeof(ContentDef));

	public TDef Resolve<TDef>(string reference) where TDef : ContentDef
		=> (TDef)ResolveCore(reference, null, typeof(TDef));

	public TDef Resolve<TDef>(string reference, ContentDef source) where TDef : ContentDef
		=> (TDef)ResolveCore(reference, source, typeof(TDef));

	public bool TryResolve<TDef>(string reference, out TDef? def) where TDef : ContentDef
	{
		if (TryResolve(reference, null, typeof(TDef), out var found))
		{
			def = (TDef?)found;
			return true;
		}

		def = null;
		return false;
	}

	public bool TryResolve<TDef>(string reference, ContentDef source, out TDef? def) where TDef : ContentDef
	{
		if (TryResolve(reference, source, typeof(TDef), out var found))
		{
			def = (TDef?)found;
			return true;
		}

		def = null;
		return false;
	}

	public IEnumerable<TDef> All<TDef>() where TDef : ContentDef
		=> (_frozenByKey is not null
			? (IEnumerable<ContentDef>)_frozenByKey.Values
			: [.. _byKey.Values]).OfType<TDef>();

	private ContentDef ResolveCore(string reference, ContentDef? source, Type expectedType)
		=> TryResolve(reference, source, expectedType, out var def)
			? def!
			: throw CreateMissing(reference, expectedType);

	private bool TryResolve(string reference, ContentDef? source, Type expectedType, out ContentDef? def)
	{
		ArgumentNullException.ThrowIfNull(reference);
		ArgumentNullException.ThrowIfNull(expectedType);

		def = null;

		var scope = source?.SourceMod.Id;

		if (!ContentKey.TryParse(reference, out var parsed))
			return TryResolveLocal(reference, null, scope, expectedType, out def);
		var key = parsed.Value;

		if (key.ModId.Length == 0) return TryResolveLocal(key.LocalId, key.Type, scope, expectedType, out def);
		def = Get(key);
		if (def is not null && expectedType.IsInstanceOfType(def)) return true;

		def = null;
		return false;
	}

	private bool TryResolveLocal(
		string localId,
		string? expectedTypeName,
		string? scopeModId,
		Type expectedType,
		out ContentDef? def)
	{
		def = null;

		if (!TryGetCandidates(localId, out var candidates)) return false;

		ContentKey firstKey = default;
		ContentDef? firstDef = null;
		var matchCount = 0;
		List<ContentKey>? ambiguous = null;

		foreach (var candidate in candidates)
		{
			if (expectedTypeName is not null && !string.Equals(candidate.Type, expectedTypeName, StringComparison.Ordinal))
				continue;

			if (scopeModId is not null && !string.Equals(candidate.ModId, scopeModId, StringComparison.Ordinal))
				continue;

			var candidateDef = Get(candidate);

			if (candidateDef is null || !expectedType.IsInstanceOfType(candidateDef)) continue;

			if (matchCount == 0)
			{
				firstKey = candidate;
				firstDef = candidateDef;
			}
			else
			{
				ambiguous ??= [firstKey];
				ambiguous.Add(candidate);
			}

			matchCount++;
		}

		switch (matchCount)
		{
			case 0:
				return false;

			case 1:
				def = firstDef;
				return def is not null;

			default:
				var known = string.Join(", ", ambiguous!.Select(key => key.ToString()));

				throw new ContentResolutionException(
					$"Content reference '{localId}' is ambiguous; candidates: {known}. " +
					"Use the fully qualified form 'mod:type/id'.");
		}
	}

	private bool TryGetCandidates(string localId, out ContentKey[] candidates)
	{
		if (_frozenByLocalId is not null)
		{
			candidates = _frozenByLocalId.TryGetValue(localId, out var frozen) ? frozen : [];
			return candidates.Length != 0;
		}

		candidates = _byLocalId.TryGetValue(localId, out var keys) ? [.. keys] : [];
		return candidates.Length != 0;
	}

	private ContentResolutionException CreateMissing(string reference, Type expectedType)
	{
		var typeName = _schema.Discriminator(expectedType);

		if (ContentKey.TryParse(reference, out var parsed) && parsed.Value.ModId.Length != 0)
			return new ContentResolutionException($"Content '{parsed.Value}' is not registered as a {typeName}.");

		return new ContentResolutionException($"Content '{reference}' is not registered as a {typeName}.");
	}

	private void ThrowIfSealed()
	{
		if (_frozenByKey is not null) throw new InvalidOperationException("Content store is already sealed");
	}
}
