using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.UI.Widgets.Buttons;

public sealed class ColoredButton() : UiButtonBase
{
	public ColoredButton(UiTheme theme) : this()
	{
		Fill = theme.ColoredButtonNormalColor;
		HoverFill = theme.ColoredButtonHoverColor;
		PressedFill = theme.ColoredButtonPressedColor;
		DisabledFill = theme.ColoredButtonDisableColor;
		Border = theme.ColoredButtonBorderColor;
		DisabledBorder = theme.ColoredButtonDisableBorderColor;
		BackgroundTexture = theme.ResolvePath(theme.ColoredButtonBackground);
		if (!BackgroundTexture.IsNull && !BackgroundTexture.IsEmpty)
			BackgroundNineSlice = theme.ColoredButtonNineSlice;
	}

	public ColorF Fill { get; set; } = new(58, 64, 76, 235);

	public ColorF HoverFill { get; set; } = new(80, 88, 104, 245);

	public ColorF PressedFill { get; set; } = new(44, 49, 58, 255);

	public ColorF DisabledFill { get; set; } = new(34, 38, 45, 220);

	public ColorF Border { get; set; } = new(118, 128, 148, 255);

	public ColorF DisabledBorder { get; set; } = new(70, 76, 88, 200);

	public float BorderThickness { get; set; } = 1f;

	protected override void DrawBackground(ISpriteBatch batch)
	{
		var fill = ResolveFill();

		if (BackgroundNineSlice is { } slice && BackgroundTexture is { IsNull: false, IsEmpty: false })
		{
			batch.DrawNineSlice(BackgroundTexture, slice, Bounds, (uint)Layer, fill);

			return;
		}

		if (BackgroundTexture is { IsNull: false, IsEmpty: false })
		{
			BackgroundTint = fill;
			base.DrawBackground(batch);

			return;
		}

		batch.Draw(
			new RenderMetadata
			{
				Layer = (uint)Layer,
				Color = fill,
				Size = Size,
			},
			Bounds.X,
			Bounds.Y);
	}

	protected override void DrawButton(ISpriteBatch batch)
	{
		var borderColor = Enabled ? Border : DisabledBorder;

		if (BorderThickness <= 0f || borderColor.A == 0) return;

		var thickness = BorderThickness;
		var border = new RenderMetadata
		{
			Layer = (uint)Layer,
			Color = borderColor,
		};

		DrawBar(batch, border, Bounds.X, Bounds.Y, Bounds.Width, thickness);
		DrawBar(batch, border, Bounds.X, Bounds.Bottom - thickness, Bounds.Width, thickness);
		DrawBar(batch, border, Bounds.X, Bounds.Y + thickness, thickness, Bounds.Height - thickness * 2f);
		DrawBar(batch, border, Bounds.Right - thickness, Bounds.Y + thickness, thickness, Bounds.Height - thickness * 2f);
	}

	private ColorF ResolveFill() => !Enabled
		? DisabledFill
		: IsPressed && IsHovered
			? PressedFill
			: IsHovered
				? HoverFill
				: Fill;

	private static void DrawBar(ISpriteBatch batch, RenderMetadata metadata, float x, float y, float width, float height)
	{
		if (width <= 0f || height <= 0f) return;

		metadata.Size = new Vector2(width, height);

		batch.Draw(metadata, x, y);
	}
}
