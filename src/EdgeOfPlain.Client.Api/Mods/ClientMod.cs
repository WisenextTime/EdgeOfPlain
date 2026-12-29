using System;
using EdgeOfPlain.Core.Mods;

namespace EdgeOfPlain.Client.Api.Mods;

public abstract class ClientMod : IDisposable
{
	private ModInfo? _boundInfo;

	public virtual ModInfo ModInfo => _boundInfo ?? throw new InvalidOperationException(
		$"ClientMod '{GetType().FullName}' has not been registered.");

	internal void BindInfo(ModInfo info) => _boundInfo = info;

	internal void UnbindInfo() => _boundInfo = null;

	public virtual void InitClient(ClientModContext context) { }

	public virtual void Dispose() => GC.SuppressFinalize(this);
}
