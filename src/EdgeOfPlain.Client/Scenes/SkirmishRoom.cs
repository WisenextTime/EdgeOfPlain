using System;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.UI;

namespace EdgeOfPlain.Client.Scenes;

public class SkirmishRoom : UiScene
{
	private MatchSession _session;
	private ClientContext _client;
	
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
				_session = MatchSession.Host(_client.RequiredSession.Content, "Player", context.GetPort(), local: true);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(context));
		}
	}
}