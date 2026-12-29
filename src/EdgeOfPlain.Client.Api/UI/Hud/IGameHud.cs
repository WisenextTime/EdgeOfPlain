using System;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Time;

namespace EdgeOfPlain.Client.Api.UI.Hud;

public interface IGameHud : IDisposable
{
	void Build(GameHudContext context);

	void Update(GameHudContext context, LogicTime time);

	bool HandleInput(GameHudContext context, IInputState input) => false;

	void OnWorldSynchronized(GameHudContext context) { }
}
