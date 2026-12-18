using System;
using System.Numerics;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Client.Scenes;

public class GameScene : Scene
{
	private WorldKey _currentWorld = WorldKey.Invalid;
	private MatchSession _session;
	
	// Coming soon, maybe...
	private bool _isMultiWorld;
	
	private SceneContext? _context;
	private MatchLoop _loop;
	private MapRenderPipeline? _pipeline;

	public GameScene(MatchSession session, bool multiWorld = false)
	{
		if (multiWorld) throw new NotImplementedException("The multiworld has not been implemented.");
		_session = session;
		_isMultiWorld = multiWorld;
		_loop = new MatchLoop(_session);
		if (_isMultiWorld) _currentWorld = WorldKey.Primary;
	}

	public override void Enter(SceneContext context)
	{
		_context = context;
	}

	public override void Update(LogicTime time, IInputState input)
	{
		_loop.Poll();
		_loop.Step(time);
		if (_pipeline is null && _session.GameMap is { } map)
		{
			_pipeline = new MapRenderPipeline(map, GameContext.RenderTarget); 
			GameContext.WorldCamera.Reset(new Camera2D(new Vector2(map.Bounds.Width / 2f, map.Bounds.Height / 2f)));
		}
	}

	public override void Draw(RenderTime time)
	{
		_loop.Poll();
		if (_pipeline is not null)
		{
			_pipeline.Begin(GameContext.WorldCamera.Current);
			_pipeline.End();
		}
	}
}