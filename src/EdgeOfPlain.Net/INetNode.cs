using System;

namespace EdgeOfPlain.Net;

public interface INetNode : IDisposable
{
	void PollEvents();
}