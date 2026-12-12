using System.Drawing;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Core.Framework.Graphics;
using Xunit;
using Zio;

namespace EdgeOfPlain.Client.Tests;

public sealed class SpriteBatchSourceTests
{
	[Fact]
	public void SourceRectangleIsRelativeToAtlasSprite()
	{
		var texture = new TextureData(
			"buttonHover",
			new UPath("/atlas"),
			new Rectangle(68, 0, 64, 64),
			new RectangleF(68f / 512f, 0f, 64f / 512f, 64f / 256f));

		var source = SpriteBatch.ResolveSource(
			new RenderMetadata { Source = new Rectangle(0, 0, 16, 16) }, texture);

		Assert.Equal(new Rectangle(68, 0, 16, 16), source);
	}
}
