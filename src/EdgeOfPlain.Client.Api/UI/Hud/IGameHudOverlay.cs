using System;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Time;

namespace EdgeOfPlain.Client.Api.UI.Hud;

public interface IGameHudOverlay : IDisposable
{
	bool IsActive(GameHudContext context) => true;

	void Build(GameHudContext context, UiElement container);

	void Update(GameHudContext context, LogicTime time) { }

	bool HandleInput(GameHudContext context, IInputState input) => false;

	void OnWorldSynchronized(GameHudContext context) { }
}
