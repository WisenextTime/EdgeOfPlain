using System;
using System.Drawing;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Api.UI.Widgets;

public sealed class MapPreview : UiElement
{
	public static readonly UPath DefaultFallbackTexture = new("/assets/client/Textures/Ui/mapPreviewDefault#main");

	private const float SelectionInset = 6f;

	private float _previewAspectRatio = 1f;

	public MapPreview()
	{
	}

	public MapPreview(UiTheme theme)
	{
		if (theme.TryGetSprite(UiThemeKeys.Textures.Selection, UiThemeKeys.NineSlices.Selection, out var texture, out var slice))
		{
			SelectionTexture = texture;
			SelectionNineSlice = slice;
		}
	}

	public bool ShowSelectionFrame { get; set; } = true;

	public UPath SelectionTexture { get; set; }

	public NineSlice? SelectionNineSlice { get; set; }

	public UPath? PreviewTexture { get; set; }

	public UPath FallbackTexture { get; set; } = DefaultFallbackTexture;

	public float PreviewAspectRatio
	{
		get => _previewAspectRatio;
		set => _previewAspectRatio = float.IsFinite(value) && value > 0f ? value : 1f;
	}

	public ColorF FrameBackgroundColor { get; set; } = new(14, 20, 28, 255);

	public bool HasPreview => PreviewTexture is { IsNull: false, IsEmpty: false };

	public void SetPreview(UPath? texture, float aspectRatio = 1f)
	{
		PreviewTexture = texture is { IsNull: false, IsEmpty: false } value ? (UPath?)value : null;
		PreviewAspectRatio = aspectRatio;
	}

	public void ClearPreview()
	{
		PreviewTexture = null;
		_previewAspectRatio = 1f;
	}

	protected override void OnDraw(ISpriteBatch batch)
	{
		if (Bounds.Width <= 0f || Bounds.Height <= 0f) return;

		var previewRect = ResolvePreviewRect();
		if (previewRect.Width <= 0f || previewRect.Height <= 0f) return;

		var baseLayer = (uint)Layer;

		batch.Draw(
			new RenderMetadata
			{
				Layer = baseLayer + 1,
				Color = FrameBackgroundColor,
				Size = new Vector2(previewRect.Width, previewRect.Height),
			},
			previewRect.X,
			previewRect.Y);

		var activeTexture = HasPreview ? PreviewTexture!.Value : FallbackTexture;
		if (!activeTexture.IsNull && !activeTexture.IsEmpty)
		{
			batch.Draw(
				new RenderMetadata
				{
					Texture = activeTexture,
					Layer = baseLayer + 2,
					Color = ColorF.White,
					Size = new Vector2(previewRect.Width, previewRect.Height),
				},
				previewRect.X,
				previewRect.Y);
		}

		if (ShowSelectionFrame && SelectionTexture is { IsNull: false, IsEmpty: false })
		{
			var frameRect = new RectangleF(
				previewRect.X - SelectionInset,
				previewRect.Y - SelectionInset,
				previewRect.Width + SelectionInset * 2f,
				previewRect.Height + SelectionInset * 2f);
			var frameLayer = baseLayer + 3;

			if (SelectionNineSlice is { } slice)
			{
				batch.DrawNineSlice(SelectionTexture, slice, frameRect, frameLayer, ColorF.White);
			}
			else
			{
				batch.Draw(
					new RenderMetadata
					{
						Texture = SelectionTexture,
						Layer = frameLayer,
						Color = ColorF.White,
						Size = new Vector2(frameRect.Width, frameRect.Height),
					},
					frameRect.X,
					frameRect.Y);
			}
		}
	}

	private RectangleF ResolvePreviewRect()
	{
		var inset = ShowSelectionFrame ? SelectionInset : 0f;
		var availableWidth = MathF.Max(0f, Bounds.Width - inset * 2f);
		var availableHeight = MathF.Max(0f, Bounds.Height - inset * 2f);
		if (availableWidth <= 0f || availableHeight <= 0f) return RectangleF.Empty;

		var aspect = HasPreview ? _previewAspectRatio : 1f;
		var availableAspect = availableWidth / availableHeight;

		float width;
		float height;
		if (availableAspect > aspect)
		{
			height = availableHeight;
			width = height * aspect;
		}
		else
		{
			width = availableWidth;
			height = width / aspect;
		}

		return new RectangleF(
			MathF.Round(Bounds.X + (Bounds.Width - width) / 2f),
			MathF.Round(Bounds.Y + (Bounds.Height - height) / 2f),
			MathF.Round(width),
			MathF.Round(height));
	}
}
