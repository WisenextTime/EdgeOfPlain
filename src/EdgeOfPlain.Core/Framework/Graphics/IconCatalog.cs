using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Threading;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Resources;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Core.Framework.Graphics;

public sealed class IconCatalog
{
	private readonly Lock _lock = new();
	private readonly Dictionary<string, UPath> _registries = new(StringComparer.OrdinalIgnoreCase);
	private bool _sealed;
	private FrozenDictionary<string, UPath> _icons = FrozenDictionary<string, UPath>.Empty;

	public bool IsSealed
	{
		get
		{
			lock (_lock) return _sealed;
		}
	}

	public void Register(UPath path, AssetReader assets)
	{
		ArgumentNullException.ThrowIfNull(assets);

		lock (_lock)
		{
			if (_sealed) throw new InvalidOperationException("Icon catalog is already sealed");
			var atlas = assets.Load<TextureAtlas>(path + ".atlas");
			foreach (var sprite in atlas.Sprites)
			{
				if (sprite.Width != 12 || sprite.Height != 12)
				{
					LogUtils.Logger<IconCatalog>()
						.LogWarning("Size of icon {id} expects 12x12, but it was received {size}. It has been skipped",
							sprite.Id,
							$"{sprite.Width}x{sprite.Height}");
					continue;
				}
				if (_registries.ContainsKey(sprite.Id))
					LogUtils.Logger<IconCatalog>()
						.LogWarning("Icon {id} has already been registered. It will be replaced", sprite.Id);
				_registries[sprite.Id] = path + "#" + sprite.Id;
			}
		}
	}

	public void Seal()
	{
		lock (_lock)
		{
			if (_sealed) return;

			_sealed = true;
			_icons = _registries.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
			_registries.Clear();
		}
	}

	public UPath GetIcon(string id) => _icons[id];

	public bool TryGetIcon(string id, out UPath icon) => _icons.TryGetValue(id, out icon);
}
