using System;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Net;
using FixedMathSharp;

namespace EdgeOfPlain.Client.Net;

public sealed class MatchLoop : IDisposable
{
	private const int MaxCatchUpFrames = 256;

	private readonly MatchSession _session;
	private readonly NetworkCommandInput _input;

	private long _tick;
	private bool _waitingForFrame;

	public MatchLoop(MatchSession session)
	{
		_session = session ?? throw new ArgumentNullException(nameof(session));
		_input = new NetworkCommandInput(session.Content);
		ResetProgress();
		session.Client.Synchronized += OnSynchronized;
	}

	public MatchSession Session => _session;

	public GameCore? Core => _session.Core;

	public GameWorld? World =>
		_session is { Core: { } core, MapKey: { } key } && core.TryGetWorld(key, out var world)
			? world
			: null;

	public NetworkCommandInput Input => _input;

	public long Tick => _tick;

	public bool IsWaitingForFrame => _waitingForFrame;

	public bool IsRunning => _session.IsStarted && World is not null;

	public bool IsDisconnected => _session.Client.Status == ClientConnectionStatus.Disconnected;

	public string? DisconnectReason => _session.Client.RejectionReason;

	public void Poll() => _session.Poll();

	public int Step(LogicTime time) => Step(time.Delta);

	public int Step(Fixed64 delta)
	{
		if (!IsRunning || IsDisconnected) return 0;

		var advanced = 0;
		while (advanced < MaxCatchUpFrames && _session.TryStep(_tick + 1, delta))
		{
			_tick++;
			advanced++;
		}

		if (advanced > 0) _waitingForFrame = false;

		if (_waitingForFrame) return advanced;

		var next = _tick + 1;
		_session.Client.Submit(next, _input);
		_session.SubmitAi(next);
		_waitingForFrame = true;

		_session.Poll();
		if (_session.TryStep(next, delta))
		{
			_tick = next;
			_waitingForFrame = false;
			advanced++;
		}

		return advanced;
	}

	public void Dispose() => _session.Client.Synchronized -= OnSynchronized;

	private void OnSynchronized() => ResetProgress();

	private void ResetProgress()
	{
		_tick = _session.Client.AppliedTick;
		_waitingForFrame = _session.Client.HasPendingSubmission;
	}
}