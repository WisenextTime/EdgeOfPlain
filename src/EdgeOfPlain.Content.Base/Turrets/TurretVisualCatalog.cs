using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Zio;

namespace EdgeOfPlain.Content.Base.Turrets;

public sealed class TurretVisualBlueprint(int id, string key, UPath? texturePath)
{
	public int Id { get; } = id;

	public string Key { get; } = key;

	public UPath? TexturePath { get; } = texturePath;
}

public sealed class TurretVisualCatalog
{
	public const int NoneId = 0;

	private readonly Lock _gate = new();
	private readonly List<TurretVisualBlueprint> _byId = [];
	private readonly Dictionary<string, int> _idByKey = new(StringComparer.Ordinal);

	public int Count
	{
		get
		{
			lock (_gate) return _byId.Count;
		}
	}

	public int Register(string key, UPath? texturePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		lock (_gate)
		{
			if (_idByKey.TryGetValue(key, out var existingId)) return existingId;

			var id = _byId.Count + 1;
			var blueprint = new TurretVisualBlueprint(id, key, texturePath);
			_byId.Add(blueprint);
			_idByKey.Add(key, id);
			return id;
		}
	}

	public TurretVisualBlueprint Get(int id)
	{
		if (TryGet(id, out var blueprint)) return blueprint;

		throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown turret visual blueprint id.");
	}

	public bool TryGet(int id, [NotNullWhen(true)] out TurretVisualBlueprint? blueprint)
	{
		lock (_gate)
		{
			var index = id - 1;
			if ((uint)index < (uint)_byId.Count)
			{
				blueprint = _byId[index];
				return true;
			}

			blueprint = null;
			return false;
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			_byId.Clear();
			_idByKey.Clear();
		}
	}
}
