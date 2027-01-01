using System.IO;

namespace EdgeOfPlain.Core.Game.Worlds;

/// <summary>
/// Deterministic match-level rules shared between lobby, simulation, network, and snapshots.
/// </summary>
public readonly record struct MatchRules(bool FogOfWarEnabled = true, bool SandboxMode = false)
{
	private const byte FogOfWarFlag = 1 << 0;
	private const byte SandboxModeFlag = 1 << 1;
	private const byte AllKnownFlags = FogOfWarFlag | SandboxModeFlag;

	public static MatchRules Default => new(FogOfWarEnabled: true, SandboxMode: false);

	public byte ToFlags()
	{
		byte flags = 0;
		if (FogOfWarEnabled) flags |= FogOfWarFlag;
		if (SandboxMode) flags |= SandboxModeFlag;
		return flags;
	}

	public static MatchRules FromFlags(byte flags)
	{
		if ((flags & ~AllKnownFlags) != 0)
			throw new InvalidDataException($"Unknown MatchRules flags: 0x{flags:X2}.");

		return new MatchRules(
			FogOfWarEnabled: (flags & FogOfWarFlag) != 0,
			SandboxMode: (flags & SandboxModeFlag) != 0);
	}
}
