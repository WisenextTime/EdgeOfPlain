using System;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Net;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Client.Scenes.Tests;

public class TestScene(ClientContext client) : Scene
{
	private readonly ClientContext _client = client ?? throw new ArgumentNullException(nameof(client));
	private MatchSession? _session;
	private SceneContext? _context;

	public override void Enter(SceneContext context)
	{
		_session = MatchSession.Host(_client.RequiredSession.Content, "Player");
		_context = context;
	}

	public override void Update(LogicTime time, IInputState input)
	{
		if (_session is null) return;
		_session.Poll();
		if (_session.Client.Status == ClientConnectionStatus.Disconnected)
			throw new InvalidOperationException($"本地对局失败：{_session.Client.RejectionReason}");

		if (!_session.IsAdministrator) return;
		var session = _session;
		_session = null;
		try
		{
			var game = new GameScene(_client, session);
			var map = _client.RequiredSession.Assets.Load<Map>("/assets/base/Map/testMap.toml");
			session.AddAi("AI");
			session.StartMatch(map);
			LogUtils.Logger<TestScene>().LogInformation("Game started.");
			_context?.Scenes.Replace(game);
		}
		catch
		{
			session.Dispose();
			throw;
		}
	}

	public override void Exit()
	{
		_session?.Dispose();
		_session = null;
		_context = null;
	}
}
