using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.UI.Widgets.Buttons
{
	public sealed class ColoredButton : UiButtonBase
	{
		public ColorF Fill { get; set; } = new(58, 64, 76, 235);

		public ColorF HoverFill { get; set; } = new(80, 88, 104, 245);

		public ColorF PressedFill { get; set; } = new(44, 49, 58, 255);

		public ColorF Border { get; set; } = new(118, 128, 148, 255);

		public float BorderThickness { get; set; } = 1f;

		public UPath? BackgroundTexture { get; set; }

		public NineSlice? Background { get; set; }

		protected override void DrawButton(ISpriteBatch batch)
		{
			var fill = IsPressed && IsHovered ? PressedFill : IsHovered ? HoverFill : Fill;

			if (Background is { } slice && BackgroundTexture is { IsEmpty: false } texture)
			{
				batch.DrawNineSlice(texture, slice, Bounds, (uint)Layer, fill);

				return;
			}

			var quad = new RenderMetadata
			{
				Layer = (uint)Layer,
				Color = fill,
				Size = Size,
			};

			batch.Draw(quad, Bounds.X, Bounds.Y);

			if (BorderThickness <= 0f || Border.A == 0) return;

			var thickness = BorderThickness;
			var border = new RenderMetadata
			{
				Layer = (uint)Layer,
				Color = Border,
			};

			DrawBar(batch, border, Bounds.X, Bounds.Y, Bounds.Width, thickness);
			DrawBar(batch, border, Bounds.X, Bounds.Bottom - thickness, Bounds.Width, thickness);
			DrawBar(batch, border, Bounds.X, Bounds.Y + thickness, thickness, Bounds.Height - thickness * 2f);
			DrawBar(batch, border, Bounds.Right - thickness, Bounds.Y + thickness, thickness, Bounds.Height - thickness * 2f);
		}

		private static void DrawBar(ISpriteBatch batch, RenderMetadata metadata, float x, float y, float width, float height)
		{
			if (width <= 0f || height <= 0f) return;

			metadata.Size = new Vector2(width, height);

			batch.Draw(metadata, x, y);
		}
	}
}
