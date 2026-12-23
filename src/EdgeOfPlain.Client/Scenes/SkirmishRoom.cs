using System;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Time;

namespace EdgeOfPlain.Client.Scenes;

public class SkirmishRoom : UiScene
{
	protected override string UiDocumentPath =>"/assets/client/UI/skirmishRoom.ui.xml";
	private MatchSession _session;
	private ClientContext _client;
	private bool _started = false;
	
	public SkirmishRoom(ClientContext client, SessionContext context) : base(client)
	{
		_client = client;
		switch (context.Type)
		{
			case SessionType.Host:
				_session = MatchSession.Host(_client.RequiredSession.Content, context.PlayerName, context.GetPort());
				break;
			case SessionType.Client:
				_session = MatchSession.Join(_client.RequiredSession.Content, context.PlayerName, context.Address,
					context.GetPort());
				break;
			case SessionType.Single:
				_session = MatchSession.Host(_client.RequiredSession.Content, context.PlayerName, 0, local: true);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(context));
		}
	}

	public override void Update(LogicTime time, IInputState input)
	{
		base.Update(time, input);
		_session.Poll();
	}

	public override void Exit()
	{
		base.Exit();
		if(!_started) _session.Dispose();
	}
}