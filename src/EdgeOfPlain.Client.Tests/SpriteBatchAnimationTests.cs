using System.Drawing;
using System.Reflection;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Core.Framework.Graphics;
using Xunit;
using Zio;

namespace EdgeOfPlain.Client.Tests;

public sealed class SpriteBatchAnimationTests
{
	[Fact]
	public void AnimationFrameDrivesQuadGeometryAndTextureCoordinates()
	{
		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target);
		var animation = new SpriteAnimation(
			[new Rectangle(0, 0, 16, 16), new Rectangle(16, 0, 16, 16)],
			frameDuration: 0.25f);

		batch.Begin();
		batch.Draw(new RenderMetadata { Animation = animation, AnimationTime = 0.3f }, 100f, 200f);
		batch.End();

		var vertices = Assert.Single(target.VertexBatches).Vertices;

		Assert.Equal(100f, vertices[0].Position.X);
		Assert.Equal(200f, vertices[0].Position.Y);
		Assert.Equal(116f, vertices[2].Position.X);
		Assert.Equal(216f, vertices[2].Position.Y);
		Assert.Equal(16f, vertices[0].TexCoords.X);
		Assert.Equal(0f, vertices[0].TexCoords.Y);
		Assert.Equal(32f, vertices[2].TexCoords.X);
		Assert.Equal(16f, vertices[2].TexCoords.Y);
	}

	[Fact]
	public void AnimationOverridesSource()
	{
		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target);
		var animation = new SpriteAnimation([new Rectangle(32, 48, 8, 8)], frameDuration: 0.25f);

		batch.Begin();
		batch.Draw(
			new RenderMetadata
			{
				Source = new Rectangle(0, 0, 16, 16),
				Animation = animation,
				AnimationTime = 0f
			},
			0f,
			0f);
		batch.End();

		var vertices = Assert.Single(target.VertexBatches).Vertices;

		Assert.Equal(8f, vertices[2].Position.X);
		Assert.Equal(8f, vertices[2].Position.Y);
		Assert.Equal(32f, vertices[0].TexCoords.X);
		Assert.Equal(48f, vertices[0].TexCoords.Y);
	}

	[Fact]
	public void AnimatedDrawsStillBatchOnTheSameLayer()
	{
		var target = new FakeRenderTarget();
		using var batch = new SpriteBatch(target);
		var animation = new SpriteAnimation(
			[new Rectangle(0, 0, 8, 8), new Rectangle(8, 0, 8, 8)],
			frameDuration: 0.25f);

		batch.Begin();
		batch.Draw(new RenderMetadata { Animation = animation, AnimationTime = 0f }, 0f, 0f);
		batch.Draw(new RenderMetadata { Animation = animation, AnimationTime = 0.25f }, 20f, 0f);
		batch.End();

		Assert.Equal(1, batch.DrawCalls);
		Assert.Equal(2, batch.DrawnSprites);

		var vertices = Assert.Single(target.VertexBatches).Vertices;

		Assert.Equal(0f, vertices[0].TexCoords.X);
		Assert.Equal(8f, vertices[6].TexCoords.X);
	}

	[Fact]
	public void AnimationFrameIsOffsetByAtlasSprite()
	{
		var texture = CreateTexture(new Rectangle(68, 0, 64, 64));
		var resolve = typeof(SpriteBatch).GetMethod("ResolveSource", BindingFlags.NonPublic | BindingFlags.Static);
		Assert.NotNull(resolve);

		var animation = new SpriteAnimation([new Rectangle(16, 0, 16, 16)], frameDuration: 0.25f);
		var source = (Rectangle?)resolve.Invoke(
			null,
			[new RenderMetadata { Animation = animation, AnimationTime = 0f }, texture]);

		Assert.Equal(new Rectangle(84, 0, 16, 16), source);
	}

	[Fact]
	public void AnimationFrameIsClampedToTheSpriteBounds()
	{
		var texture = CreateTexture(new Rectangle(68, 0, 64, 64));
		var resolve = typeof(SpriteBatch).GetMethod("ResolveSource", BindingFlags.NonPublic | BindingFlags.Static);
		Assert.NotNull(resolve);

		var animation = new SpriteAnimation([new Rectangle(60, 0, 16, 16)], frameDuration: 0.25f);
		var source = (Rectangle?)resolve.Invoke(
			null,
			[new RenderMetadata { Animation = animation, AnimationTime = 0f }, texture]);

		Assert.Equal(new Rectangle(128, 0, 4, 16), source);
	}

	private static TextureData CreateTexture(Rectangle source)
	{
		var constructor = typeof(TextureData).GetConstructor(
			BindingFlags.NonPublic | BindingFlags.Instance,
			binder: null,
			[typeof(UPath), typeof(string), typeof(UPath), typeof(Rectangle), typeof(RectangleF)],
			modifiers: null);

		Assert.NotNull(constructor);

		return (TextureData)constructor.Invoke(
			[
				TextureData.MakeKey(new UPath("/atlas"), "frame"),
				"frame",
				new UPath("/atlas"),
				source,
				new RectangleF(source.X / 512f, source.Y / 512f, source.Width / 512f, source.Height / 512f)
			]);
	}
}
