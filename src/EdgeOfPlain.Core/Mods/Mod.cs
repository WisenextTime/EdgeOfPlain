using System;

namespace EdgeOfPlain.Core.Mods;

public class Mod
{
	private ModInfo? _boundInfo;

	public virtual ModInfo ModInfo => _boundInfo ?? throw new InvalidOperationException(
		$"Mod '{GetType().FullName}' has not been registered.");

	public virtual Type[]? RegisterTypes { get; protected set; } = null;

	internal void BindInfo(ModInfo info) => _boundInfo = info;

	internal void UnbindInfo() => _boundInfo = null;

	public virtual void InitMod(ModContext context) { }
	public virtual void Preload() { }
}