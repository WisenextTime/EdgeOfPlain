using EdgeOfPlain.Core.Framework.IO;

namespace EdgeOfPlain.Content.Base;

public static class BaseAssets
{
	public static AssemblyResourceFileSystem Content { get; } = new(typeof(BaseAssets).Assembly);
}
