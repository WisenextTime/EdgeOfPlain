using System;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Core.Framework.Graphics;
using SFML.Graphics;
using SFML.System;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class SpriteBatchClipTests : IDisposable
{
	private readonly ClientAssetCatalog _assets = new();
	private readonly UiFonts _fonts = new();

	public void Dispose()
	{
		_assets.Dispose();
		_fonts.Dispose();
	}

	private SpriteBatch CreateBatch(FakeRenderTarget target) => new(target, _assets, _fonts);
	[Fact]
	public void UiElementClipsChildrenToItsBounds()
	{
		var target = new FakeRenderTarget();
		using var batch = CreateBatch(target);

		var root = new UiRoot();
		var panel = new DrawingElement { ClipChildren = true };
		panel.SetAnchored(Vector2.Zero, new Vector2(100f, 100f), new Vector2(200f, 100f));

		var child = new DrawingElement();
		child.SetAnchored(Vector2.Zero, new Vector2(150f, 10f), new Vector2(80f, 20f));

		panel.Add(child);
		root.Add(panel);
		root.Resize(new Vector2(800f, 600f));

		batch.Begin();
		root.Draw(batch);
		batch.End();

		Assert.Equal(2, target.Scissors.Count);
		Assert.Equal(Rect(0f, 0f, 1f, 1f), target.Scissors[0]);
		Assert.Equal(Rect(100f / 1280f, 100f / 720f, 200f / 1280f, 100f / 720f), target.Scissors[1]);
	}

	[Fact]
	public void NestedClipsIntersectAndRestore()
	{
		var target = new FakeRenderTarget();
		using var batch = CreateBatch(target);
		var metadata = new RenderMetadata { Layer = 1, Size = new Vector2(8f, 8f) };

		batch.Begin();
		batch.Draw(metadata, 0f, 0f);

		batch.PushClip(new RectangleF(10f, 20f, 100f, 80f));
		batch.Draw(metadata, 0f, 0f);

		batch.PushClip(new RectangleF(50f, 40f, 200f, 200f));
		batch.Draw(metadata, 0f, 0f);
		batch.PopClip();

		batch.Draw(metadata, 0f, 0f);
		batch.PopClip();

		batch.Draw(metadata, 0f, 0f);
		batch.End();

		Assert.Equal(5, target.Scissors.Count);
		Assert.Equal(Rect(0f, 0f, 1f, 1f), target.Scissors[0]);
		Assert.Equal(Rect(10f / 1280f, 20f / 720f, 100f / 1280f, 80f / 720f), target.Scissors[1]);
		Assert.Equal(Rect(50f / 1280f, 40f / 720f, 60f / 1280f, 60f / 720f), target.Scissors[2]);
		Assert.Equal(Rect(10f / 1280f, 20f / 720f, 100f / 1280f, 80f / 720f), target.Scissors[3]);
		Assert.Equal(Rect(0f, 0f, 1f, 1f), target.Scissors[4]);
	}

	private static FloatRect Rect(float left, float top, float width, float height)
		=> new(new Vector2f(left, top), new Vector2f(width, height));

	private sealed class DrawingElement : UiElement
	{
		protected override void OnDraw(ISpriteBatch batch)
		{
			batch.Draw(new RenderMetadata { Layer = (uint)Layer, Size = Size }, Bounds.X, Bounds.Y);
		}
	}
}