using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Client.Api.UI.Hud;

public sealed class GameHudRegistry
{
	public const string DefaultKey = "default";

	public readonly record struct OverlayEntry(string Id, Func<GameHudContext, IGameHudOverlay> Factory, int Order);

	private readonly Dictionary<string, Func<GameHudContext, IGameHud>> _huds =
		new(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, OverlayEntry> _overlays =
		new(StringComparer.OrdinalIgnoreCase);

	public Func<IMatchSessionView, string?>? ActiveHudKeyResolver { get; set; }

	public IReadOnlyDictionary<string, Func<GameHudContext, IGameHud>> Huds => _huds;

	public void RegisterHud(string key, Func<GameHudContext, IGameHud> factory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(factory);
		_huds[key] = factory;
	}

	public bool UnregisterHud(string key, Func<GameHudContext, IGameHud>? expected = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		if (!_huds.TryGetValue(key, out var current)) return false;
		if (expected is not null && !ReferenceEquals(current, expected)) return false;
		return _huds.Remove(key);
	}

	public bool TryResolveHud(string? key, [NotNullWhen(true)] out Func<GameHudContext, IGameHud>? factory,
		bool fallbackToDefault = true)
	{
		if (!string.IsNullOrWhiteSpace(key))
		{
			if (_huds.TryGetValue(key, out factory))
				return true;

			if (!key.Contains(':'))
			{
				var suffix = ":" + key;
				Func<GameHudContext, IGameHud>? match = null;
				var ambiguous = false;

				foreach (var (candidateKey, candidate) in _huds)
				{
					if (!candidateKey.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
					if (match is not null)
					{
						ambiguous = true;
						break;
					}

					match = candidate;
				}

				if (!ambiguous && match is not null)
				{
					factory = match;
					return true;
				}
			}
		}

		if (fallbackToDefault)
			return _huds.TryGetValue(DefaultKey, out factory);

		factory = null;
		return false;
	}

	public void RegisterOverlay(string id, Func<GameHudContext, IGameHudOverlay> factory, int order = 0)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentNullException.ThrowIfNull(factory);
		_overlays[id] = new OverlayEntry(id, factory, order);
	}

	public bool UnregisterOverlay(string id, Func<GameHudContext, IGameHudOverlay>? expected = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		if (!_overlays.TryGetValue(id, out var current)) return false;
		if (expected is not null && !ReferenceEquals(current.Factory, expected)) return false;
		return _overlays.Remove(id);
	}

	public IReadOnlyList<OverlayEntry> GetOverlays()
		=> [.. _overlays.Values
			.OrderBy(static entry => entry.Order)
			.ThenBy(static entry => entry.Id, StringComparer.Ordinal)];

	public string? ResolveHudKey(IMatchSessionView match, string? explicitKey = null)
	{
		ArgumentNullException.ThrowIfNull(match);
		if (!string.IsNullOrWhiteSpace(explicitKey))
			return explicitKey;

		var resolved = ActiveHudKeyResolver?.Invoke(match);
		if (!string.IsNullOrWhiteSpace(resolved))
			return resolved;

		if (match.LocalFactionId is { } factionId &&
		    match.Content.Store.Get<FactionDef>(factionId) is { } faction)
			return faction.ResolveHudKey();

		return null;
	}

	public void Clear()
	{
		_huds.Clear();
		_overlays.Clear();
		ActiveHudKeyResolver = null;
	}
}
