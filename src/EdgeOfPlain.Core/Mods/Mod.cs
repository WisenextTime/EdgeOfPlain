using System;

namespace EdgeOfPlain.Core.Mods;

public class Mod
{
	public virtual ModInfo ModInfo => ModRegistry.GetInfo(this);
	public virtual Type[]? RegisterTypes { get; protected set; } = null;

	public virtual void InitMod(ModContext context) { }
	public virtual void Preload() { }
}