using System;

namespace EdgeOfPlain.Core.Framework.Mods.Loading;

public enum ModLoadPhase
{
	Discovery,
	Initialization,
	Commit,
}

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
