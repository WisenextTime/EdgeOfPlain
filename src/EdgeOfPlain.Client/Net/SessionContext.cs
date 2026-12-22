namespace EdgeOfPlain.Client.Net;

public enum SessionType
{
	Host,
	Client,
	Single,
}

public readonly record struct SessionContext(SessionType Type, string Address, int? Port, string PlayerName)
{
	public const int DefaultPort = 27015;
	public int GetPort() => Port ?? DefaultPort;
}