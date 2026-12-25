using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Game.Commands;
using Zio;

namespace EdgeOfPlain.Core.Mods.Loading;

public static class ModChecksum
{
	public static string Compute(
		IReadOnlyList<Mod> loadedMods,
		IReadOnlyList<ModPackage> loadedPackages,
		CommandRegistry commands,
		Version? gameVersion = null)
	{
		ArgumentNullException.ThrowIfNull(loadedMods);
		ArgumentNullException.ThrowIfNull(loadedPackages);
		ArgumentNullException.ThrowIfNull(commands);
		using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

		AddString(hash, (gameVersion ?? Globals.GameVersion).ToString());
		foreach (var mod in loadedMods)
		{
			AddString(hash, mod.ModInfo.Id);
			AddString(hash, mod.ModInfo.Version.ToString());
		}
		foreach (var signature in commands.NetworkSignatures) AddString(hash, signature);

		foreach (var package in loadedPackages.Where(package => package.ContributesToChecksum)
			         .OrderBy(package => package.ModId, StringComparer.Ordinal))
		{
			AddString(hash, package.ModId);
			AddFiles(hash, package.Root, UPath.Root);
		}

		return Convert.ToHexString(hash.GetHashAndReset());
	}

	private static void AddFiles(IncrementalHash hash, IFileSystem system, UPath root)
	{
		if (!system.DirectoryExists(root)) return;

		foreach (var path in system.EnumerateFiles(root, "*", SearchOption.AllDirectories)
			         .Where(path => !ModPackage.IsClientAssemblyPath(path))
			         .OrderBy(path => path.FullName, StringComparer.Ordinal))
		{
			AddString(hash, path.FullName);
			using var stream = system.OpenReadShared(path);
			hash.AppendData(SHA256.HashData(stream));
		}
	}

	private static void AddString(IncrementalHash hash, string value)
	{
		var bytes = Encoding.UTF8.GetBytes(value);
		AddLength(hash, bytes.Length);
		hash.AppendData(bytes);
	}

	private static void AddLength(IncrementalHash hash, long value)
	{
		Span<byte> length = stackalloc byte[sizeof(long)];
		BinaryPrimitives.WriteInt64LittleEndian(length, value);
		hash.AppendData(length);
	}
}
