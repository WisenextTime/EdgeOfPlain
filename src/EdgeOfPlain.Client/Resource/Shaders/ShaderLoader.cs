using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Mods;
using Microsoft.Extensions.Logging;
using SFML.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Resource.Shaders;

public sealed class ShaderLoader
{
	public const string DirectoryName = "Shaders";

	private readonly List<UPath> _pending = [];
	private readonly HashSet<UPath> _seen = new(UPathComparer.Ordinal);
	private int _next;

	public int PendingCount => _pending.Count;

	public bool Register(ModResourcePipeline pipeline) => pipeline.TryRegister(DirectoryName, Collect);

	public bool WarmupNext(ClientAssetCatalog catalog, out int completed, out int total)
	{
		ArgumentNullException.ThrowIfNull(catalog);

		completed = _next;
		total = _pending.Count;

		if (_next >= _pending.Count) return false;

		var path = _pending[_next++];

		try
		{
			_ = catalog.Get<Shader>(path);
		}
		catch (Exception e)
		{
			LogUtils.Logger<ShaderLoader>().LogError("Failed to compile shader '{Path}': {EMessage}", path, e.Message);
		}

		completed = _next;

		return true;
	}

	private void Collect(ModResourceDirectory directory)
	{
		foreach (var file in directory.Files)
		{
			if (!_seen.Add(file)) continue;

			_pending.Add(file);
		}
	}
}
