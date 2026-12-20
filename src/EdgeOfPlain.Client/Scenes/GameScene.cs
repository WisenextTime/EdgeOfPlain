using System;
using System.Numerics;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Client.Scenes;

public class GameScene : Scene
{
	private readonly ClientContext _client;
	private WorldKey _currentWorld = WorldKey.Invalid;
	private readonly MatchSession _session;

	// Coming soon, maybe...
	private readonly bool _isMultiWorld;

	private SceneContext? _context;
	private readonly MatchLoop _loop;
	private MapRenderPipeline? _pipeline;
	private bool _subscribed;
	private bool _exited;

	public GameScene(ClientContext client, MatchSession session, bool multiWorld = false)
	{
		if (multiWorld) throw new NotImplementedException("The multiworld has not been implemented.");
		_client = client ?? throw new ArgumentNullException(nameof(client));
		_session = session ?? throw new ArgumentNullException(nameof(session));
		_isMultiWorld = multiWorld;
		_loop = new MatchLoop(_session);
		if (_isMultiWorld) _currentWorld = WorldKey.Primary;
	}

	public override void Enter(SceneContext context)
	{
		_context = context;
		_exited = false;
		if (!_subscribed)
		{
			_session.Client.Synchronized += OnSynchronized;
			_subscribed = true;
		}
	}

	public override void Update(LogicTime time, IInputState input)
	{
		_loop.Poll();
		_loop.Step(time);
		EnsurePipeline();
	}

	public override void Draw(RenderTime time)
	{
		if (_pipeline is not null)
		{
			_pipeline.Begin(_client.WorldCamera.Current);
			_pipeline.End();
		}
	}

	public override void Exit()
	{
		if (_exited) return;
		_exited = true;

		if (_subscribed)
		{
			_session.Client.Synchronized -= OnSynchronized;
			_subscribed = false;
		}

		_pipeline?.Dispose();
		_pipeline = null;
		_loop.Dispose();
		_session.Dispose();
		_context = null;
	}

	private void OnSynchronized()
	{
		_pipeline?.Dispose();
		_pipeline = null;
		EnsurePipeline();
	}

	private void EnsurePipeline()
	{
		if (_pipeline is null && _session.GameMap is { } map)
		{
			_pipeline = new MapRenderPipeline(map, _client);
			_client.WorldCamera.Reset(new Camera2D(new Vector2(map.Bounds.Width / 2f, map.Bounds.Height / 2f)));
		}
	}
}
