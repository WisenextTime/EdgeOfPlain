namespace EdgeOfPlain.Client.Net;

public enum SessionType
{
	Host,
	Client,
	Single,
}

public readonly record struct SessionContext(
	SessionType Type,
	string PlayerName,
	string Address = "localhost",
	int? Port = null)
{
	public const int DefaultPort = 27015;
	public int GetPort() => Port ?? DefaultPort;
}