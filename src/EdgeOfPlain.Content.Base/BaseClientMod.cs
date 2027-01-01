using System;
using EdgeOfPlain.Client.Api.Mods;
using EdgeOfPlain.Content.Base.UI;
using EdgeOfPlain.Core.Mods;

namespace EdgeOfPlain.Content.Base;

public class BaseClientMod : ClientMod
{
	public override ModInfo ModInfo { get; } = new("base", new Version(1, 0, 0), "WisenextTime", "The base pack of game.");

	public override void InitClient(ClientModContext context)
	{
		context.RegisterHud("example", static _ => new ExampleFactionHud());
		context.RegisterHudOverlay("warSandbox", static _ => new WarSandboxHudOverlay(), order: 100);
	}
}
