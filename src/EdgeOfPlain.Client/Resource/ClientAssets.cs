using System;
using EdgeOfPlain.Core.Framework.IO;

namespace EdgeOfPlain.Client.Resource;

public static class ClientAssets
{
	public const string Namespace = "client";
	public const string BootstrapFolder = "Preload";

	public static AssemblyResourceFileSystem Bootstrap { get; } = new(
		typeof(ClientAssets).Assembly, include: IsBootstrapPath);

	public static AssemblyResourceFileSystem Resources { get; } = new(
		typeof(ClientAssets).Assembly, include: path => !IsBootstrapPath(path));

	public static bool IsBootstrapPath(string path)
		=> path.Equals(BootstrapFolder, StringComparison.OrdinalIgnoreCase)
		   || path.StartsWith(BootstrapFolder + "/", StringComparison.OrdinalIgnoreCase);
}
