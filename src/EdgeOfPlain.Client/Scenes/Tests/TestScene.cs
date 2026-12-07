using System;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Core.Definitions.Worlds;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Resource;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Net;
using EdgeOfPlain.Core.Utils;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Client.Scenes.Tests;

public class TestScene : Scene
{
	private MatchSession? _session;
	private SceneContext? _context;
	public override void Enter(SceneContext context)
	{
		_session = MatchSession.Host("Player");
		_context = context;
	}
	public override void Update(LogicTime time, IInputState input)
	{
		if(_session is null) return;
		_session.Poll();
		if (_session.Client.Status == ClientConnectionStatus.Disconnected)
			throw new InvalidOperationException($"本地对局失败：{_session.Client.RejectionReason}");

		if (!_session.IsAdministrator) return;
		var game = new GameScene(_session);
		var map = AssetsManager.LoadResource<Map>("/assets/base/Map/testMap.toml");
		_session.AddAi("AI"); 
		_session.StartMatch(map);
		LogUtils.Logger<TestScene>().LogInformation("Game started.");
		_context?.Scenes.Replace(game);
	}
	
}