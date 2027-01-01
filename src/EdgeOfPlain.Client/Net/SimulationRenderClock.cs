using EdgeOfPlain.Core.Framework.Time;
using FixedMathSharp;

namespace EdgeOfPlain.Client.Net;

internal struct SimulationRenderClock(Fixed64 stepDuration)
{
	private readonly Fixed64 _stepDuration = stepDuration > Fixed64.Zero ? stepDuration : GameLoop.DefaultFixedStep;
	private Fixed64 _elapsed;
	private int _pendingSteps;

	public Fixed64 Alpha { get; private set; }

	public void RecordSteps(int steps)
	{
		if (steps > 0) _pendingSteps += steps;
	}

	public Fixed64 Advance(Fixed64 frameDelta)
	{
		if (frameDelta > Fixed64.Zero) _elapsed += frameDelta;

		if (_pendingSteps > 0)
		{
			var consumed = (Fixed64)_pendingSteps * _stepDuration;
			_elapsed = _elapsed > consumed ? FixedMath.Min(_elapsed - consumed, _stepDuration) : Fixed64.Zero;
			_pendingSteps = 0;
		}
		else if (_elapsed > _stepDuration)
		{
			_elapsed = _stepDuration;
		}

		Alpha = FixedMath.Clamp(_elapsed / _stepDuration, Fixed64.Zero, Fixed64.One);
		return Alpha;
	}

	public void Reset()
	{
		_elapsed = Fixed64.Zero;
		_pendingSteps = 0;
		Alpha = Fixed64.Zero;
	}
}
