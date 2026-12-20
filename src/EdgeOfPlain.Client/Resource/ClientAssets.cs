using System;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core.Framework.IO;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Client.Resource;

public static class ClientAssets
{
	public const string BootstrapFolder = "Preload";

	public static AssemblyResourceFileSystem Bootstrap { get; } = new(
		typeof(ClientAssets).Assembly, include: IsBootstrapPath);

	public static AssemblyResourceFileSystem UiOverlay { get; } = new(
		typeof(ClientAssets).Assembly, include: path => !IsBootstrapPath(path));

	public static IFileSystem CreateBaseAssets()
	{
		var aggregate = new AggregateFileSystem(BaseAssets.Content, owned: false);
		aggregate.AddFileSystem(UiOverlay);
		return aggregate;
	}

	public static bool IsBootstrapPath(string path)
		=> path.Equals(BootstrapFolder, StringComparison.OrdinalIgnoreCase)
		   || path.StartsWith(BootstrapFolder + "/", StringComparison.OrdinalIgnoreCase);
}
