using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.UI.Widgets.Buttons
{
	public sealed class TextureButton : UiButtonBase
	{
		public UPath? NormalTexture { get; set; }

		public UPath? HoverTexture { get; set; }

		public UPath? PressedTexture { get; set; }
		public NineSlice? Background { get; set; }

		public ColorF Tint { get; set; } = ColorF.White;

		public ColorF DisabledTint { get; set; } = new(255, 255, 255, 120);

		protected override void DrawButton(ISpriteBatch batch)
		{
			var texture = ResolveTexture();

			if (texture is not { IsEmpty: false } path) return;

			var color = Enabled ? Tint : DisabledTint;

			if (Background is { } slice)
			{
				batch.DrawNineSlice(path, slice, Bounds, (uint)Layer, color);

				return;
			}

			batch.Draw(
				new RenderMetadata
				{
					Texture = path,
					Layer = (uint)Layer,
					Color = color,
					Size = Size,
				},
				Bounds.X,
				Bounds.Y);
		}

		private UPath? ResolveTexture()
		{
			if (IsPressed && IsHovered) return PressedTexture ?? HoverTexture ?? NormalTexture;
			if (IsHovered) return HoverTexture ?? NormalTexture;

			return NormalTexture;
		}
	}
}
