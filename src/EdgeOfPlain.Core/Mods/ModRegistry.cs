using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using EdgeOfPlain.Core.Framework.IO;

namespace EdgeOfPlain.Core.Mods;

public sealed class ModRegistry
{
	private readonly List<Mod> _mods = [];
	private readonly Dictionary<Mod, ModInfo> _infos = [];
	private readonly ReadOnlyCollection<Mod> _modsView;
	private readonly IReadOnlySet<string> _reservedIds = ModFileSystem.ReservedNamespaces;
	private bool _frozen;

	public ModRegistry()
	{
		_modsView = _mods.AsReadOnly();
	}

	public IReadOnlyList<Mod> RegisteredMods => _modsView;

	public void Register(Mod mod, ModInfo info)
		=> RegisterCore(mod, info, allowReservedId: false);

	internal void RegisterBuiltIn(Mod mod, ModInfo info)
		=> RegisterCore(mod, info, allowReservedId: true);

	private void RegisterCore(Mod mod, ModInfo info, bool allowReservedId)
	{
		if (_frozen) throw new InvalidOperationException("Mods are already loaded, the registry can not be changed any more.");
		ArgumentNullException.ThrowIfNull(mod);
		if (string.IsNullOrEmpty(info.Id)) throw new ArgumentException("Mod must have a non-empty id.", nameof(info));
		if (!allowReservedId && _reservedIds.Contains(info.Id))
			throw new InvalidOperationException($"Mod '{info.Id}' uses an internal reserved id");
		if (_infos.Values.Any(existing => string.Equals(existing.Id, info.Id, StringComparison.Ordinal)))
			throw new InvalidOperationException($"Mod '{info.Id}' has already been registered");

		mod.BindInfo(info);
		_infos.Add(mod, info);
		_mods.Add(mod);
	}

	public ModInfo GetInfo(Mod mod)
		=> _infos.TryGetValue(mod, out var info)
			? info
			: throw new InvalidOperationException($"Mod '{mod.GetType().FullName}' has not been registered.");

	internal void Unregister(Mod mod)
	{
		if (_infos.Remove(mod))
			mod.UnbindInfo();
		_mods.Remove(mod);
	}

	internal void Freeze() => _frozen = true;
}