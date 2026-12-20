using System;

namespace EdgeOfPlain.Core.Mods.Loading;

public enum ModLoadPhase
{
	Discovery,
	Initialization,
	Commit,
}

public sealed record ModLoadIssue(string? ModId, ModLoadPhase Phase, string? Path, string Message);

public sealed class ModLoadException(
	string? modId,
	ModLoadPhase phase,
	string? packagePath,
	string message,
	Exception? innerException = null)
	: Exception(message, innerException)
{
	public string? ModId { get; } = modId;
	public ModLoadPhase Phase { get; } = phase;
	public string? PackagePath { get; } = packagePath;
}
