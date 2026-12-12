using System.Drawing;
using System.Reflection;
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
		var constructor = typeof(TextureData).GetConstructor(
			BindingFlags.NonPublic | BindingFlags.Instance,
			binder: null,
			[typeof(UPath), typeof(string), typeof(UPath), typeof(Rectangle), typeof(RectangleF)],
			modifiers: null);

		Assert.NotNull(constructor);

		var texture = (TextureData)constructor.Invoke(
			[
				TextureData.MakeKey(new UPath("/atlas"), "buttonHover"),
				"buttonHover",
				new UPath("/atlas"),
				new Rectangle(68, 0, 64, 64),
				new RectangleF(68f / 512f, 0f, 64f / 512f, 64f / 256f)
			]);

		var resolve = typeof(SpriteBatch).GetMethod("ResolveSource", BindingFlags.NonPublic | BindingFlags.Static);
		Assert.NotNull(resolve);

		var source = (Rectangle?)resolve.Invoke(
			null,
			[new RenderMetadata { Source = new Rectangle(0, 0, 16, 16) }, texture]);

		Assert.Equal(new Rectangle(68, 0, 16, 16), source);
	}
}
