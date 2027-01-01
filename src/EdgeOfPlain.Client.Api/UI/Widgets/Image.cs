using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public sealed class Image : UiElement
{
	public UPath Texture { get; set; }

	public Rectangle? Source { get; set; }

	public NineSlice? NineSlice { get; set; }

	public ColorF Tint { get; set; } = ColorF.White;

	public bool PreserveAspect { get; set; }

	public float AspectRatio { get; set; } = 1f;

	protected override void OnDraw(ISpriteBatch batch)
	{
		if (Texture.IsNull || Texture.IsEmpty) return;

		var destination = ResolveDestination();
		if (destination.Width <= 0f || destination.Height <= 0f) return;

		if (NineSlice is { } slice)
		{
			batch.DrawNineSlice(
				PrepareDrawMetadata((uint)Layer, Tint, texture: Texture),
				slice,
				destination);
			return;
		}

		batch.Draw(
			PrepareDrawMetadata(
				(uint)Layer,
				Tint,
				new Vector2(destination.Width, destination.Height),
				texture: Texture,
				source: Source),
			destination.X,
			destination.Y);
	}

	private RectangleF ResolveDestination()
	{
		if (!PreserveAspect || Bounds.Width <= 0f || Bounds.Height <= 0f) return Bounds;

		var aspect = Source is { Width: > 0, Height: > 0 } src
			? src.Width / (float)src.Height
			: AspectRatio > 0f ? AspectRatio : 1f;

		var boundsAspect = Bounds.Width / Bounds.Height;
		if (boundsAspect > aspect)
		{
			var width = Bounds.Height * aspect;
			return new RectangleF(
				Bounds.X + (Bounds.Width - width) / 2f,
				Bounds.Y,
				width,
				Bounds.Height);
		}

		var height = Bounds.Width / aspect;
		return new RectangleF(
			Bounds.X,
			Bounds.Y + (Bounds.Height - height) / 2f,
			Bounds.Width,
			height);
	}
}
