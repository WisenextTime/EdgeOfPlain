using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Threading;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Resources;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Core.Framework.Graphics;

public static class IconManager
{
	private static Dictionary<string, UPath> _registries = new(StringComparer.OrdinalIgnoreCase);
	private static Lock _lock = new();
	private static bool _sealed;
	
	private static FrozenDictionary<string, UPath> _icons = FrozenDictionary<string, UPath>.Empty;
	
	public static void Register(UPath path)
	{
		lock (_lock)
		{
			if (_sealed) throw new InvalidOperationException("Icon manager is already sealed");
			var atlas = AssetsManager.LoadResource<TextureAtlas>(path + ".atlas");
			foreach (var sprite in atlas.Sprites)
			{
				if (sprite.Width != 12 || sprite.Height != 12)
				{
					LogUtils.Logger(typeof(IconManager))
						.LogWarning("Size of icon {id} expects 12x12, but it was received {size}. It has been skipped",
							sprite.Id,
							$"{sprite.Width}x{sprite.Height}");
					continue;
				}
				if (_registries.ContainsKey(sprite.Id))
					LogUtils.Logger(typeof(IconManager))
						.LogWarning("Icon {id} has already been registered. It will be replaced", sprite.Id);
				_registries[sprite.Id] = path + "#" + sprite.Id;
			}
		}
	}

	public static void Seal()
	{
		lock (_lock)
		{
			if (_sealed) return;

			_sealed = true;
			_icons = _registries.ToFrozenDictionary();
			_registries.Clear();
		}
	}

	public static UPath GetIcon(string id) => _icons[id];
	public static bool TryGetIcon(string id, out UPath icon) => _icons.TryGetValue(id, out icon);

	internal static void Reset()
	{
		lock (_lock)
		{
			if (!_sealed) return;

			_sealed = false;
			_icons = FrozenDictionary<string, UPath>.Empty;
			_registries.Clear();
		}
	}
}