using System;
using System.Numerics;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.UI.Layouts;

public enum LayoutDirection
{
	Horizontal,
	Vertical,
}

public enum MainAxisAlignment
{
	Start,
	Center,
	End,
	SpaceBetween,
}

public enum CrossAxisAlignment
{
	Start,
	Center,
	End,
	Stretch,
}

public sealed class LinearLayout() : UiElement, IUiXmlElement
{
	private bool _layingOut;

	public LinearLayout(LayoutDirection direction) : this()
	{
		Direction = direction;
	}

	public LayoutDirection Direction { get; set; } = LayoutDirection.Horizontal;

	public float Spacing { get; set; } = 8f;

	public float PaddingLeft { get; set; }

	public float PaddingTop { get; set; }

	public float PaddingRight { get; set; }

	public float PaddingBottom { get; set; }

	public MainAxisAlignment MainAxisAlignment { get; set; } = MainAxisAlignment.Start;

	public CrossAxisAlignment CrossAxisAlignment { get; set; } = CrossAxisAlignment.Start;

	public bool FitContent { get; set; }

	public void SetPadding(float all) => SetPadding(all, all, all, all);

	public void SetPadding(float horizontal, float vertical) => SetPadding(horizontal, vertical, horizontal, vertical);

	public void SetPadding(float left, float top, float right, float bottom)
	{
		PaddingLeft = left;
		PaddingTop = top;
		PaddingRight = right;
		PaddingBottom = bottom;
	}

	bool IUiXmlElement.TrySetXmlAttribute(string name, string value, in UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "padding":
				var (left, top, right, bottom) = UiXmlParsers.ParsePadding(value, name);
				SetPadding(left, top, right, bottom);
				return true;
			case "mainalign":
				MainAxisAlignment = UiXmlParsers.ParseEnum<MainAxisAlignment>(value, name);
				return true;
			case "crossalign":
				CrossAxisAlignment = UiXmlParsers.ParseEnum<CrossAxisAlignment>(value, name);
				return true;
			default:
				return false;
		}
	}

	public Vector2 MeasureContentSize()
	{
		var horizontal = Direction == LayoutDirection.Horizontal;
		var mainTotal = 0f;
		var crossMax = 0f;
		var count = 0;

		foreach (var child in Children)
		{
			if (!child.Visible) continue;

			var childSize = child.Size;
			if (childSize is { X: 0f, Y: 0f } && child.AnchorMin == child.AnchorMax)
				childSize = child.OffsetMax - child.OffsetMin;

			if (horizontal)
			{
				mainTotal += childSize.X;
				if (childSize.Y > crossMax) crossMax = childSize.Y;
			}
			else
			{
				mainTotal += childSize.Y;
				if (childSize.X > crossMax) crossMax = childSize.X;
			}

			count++;
		}

		if (count > 1) mainTotal += Spacing * (count - 1);

		var width = (horizontal ? mainTotal : crossMax) + PaddingLeft + PaddingRight;
		var height = (horizontal ? crossMax : mainTotal) + PaddingTop + PaddingBottom;
		return new Vector2(MathF.Max(0f, width), MathF.Max(0f, height));
	}

	protected override Vector2? GetContentSize(ISpriteBatch batch)
		=> FitContent || (HasAlignment && !HasExplicitAlignmentSize)
			? MeasureContentSize()
			: base.GetContentSize(batch);

	protected override void OnLayout()
	{
		if (_layingOut) return;

		_layingOut = true;
		try
		{
			if (HasAlignment && !HasExplicitAlignmentSize)
			{
				ResolveAlignment(MeasureContentSize());
			}
			else if (FitContent && !HasAlignment && AnchorMin == AnchorMax)
			{
				SetSize(MeasureContentSize());
			}

			var horizontal = Direction == LayoutDirection.Horizontal;

			var contentLeft = Bounds.X + PaddingLeft;
			var contentTop = Bounds.Y + PaddingTop;
			var contentWidth = MathF.Max(0f, Bounds.Width - PaddingLeft - PaddingRight);
			var contentHeight = MathF.Max(0f, Bounds.Height - PaddingTop - PaddingBottom);
			var mainSize = horizontal ? contentWidth : contentHeight;
			var crossSize = horizontal ? contentHeight : contentWidth;

			var total = 0f;
			var count = 0;

			foreach (var child in Children)
			{
				if (!child.Visible) continue;

				total += horizontal ? child.Size.X : child.Size.Y;
				count++;
			}

			if (count == 0) return;

			var spacing = Spacing;
			var cursor = horizontal ? contentLeft : contentTop;

			switch (MainAxisAlignment)
			{
				case MainAxisAlignment.Center:
					cursor += (mainSize - total - spacing * (count - 1)) / 2f;
					break;

				case MainAxisAlignment.End:
					cursor += mainSize - total - spacing * (count - 1);
					break;

				case MainAxisAlignment.SpaceBetween:
					spacing = count > 1 ? MathF.Max(0f, (mainSize - total) / (count - 1)) : 0f;
					break;
			}

			foreach (var child in Children)
			{
				if (!child.Visible) continue;

				var width = child.Size.X;
				var height = child.Size.Y;

				if (CrossAxisAlignment == CrossAxisAlignment.Stretch)
				{
					if (horizontal) height = crossSize;
					else width = crossSize;
				}

				float x;
				float y;

				if (horizontal)
				{
					x = cursor;
					y = CrossAxisAlignment switch
					{
						CrossAxisAlignment.Center => contentTop + (crossSize - height) / 2f,
						CrossAxisAlignment.End => contentTop + crossSize - height,
						_ => contentTop,
					};
				}
				else
				{
					y = cursor;
					x = CrossAxisAlignment switch
					{
						CrossAxisAlignment.Center => contentLeft + (crossSize - width) / 2f,
						CrossAxisAlignment.End => contentLeft + crossSize - width,
						_ => contentLeft,
					};
				}

				child.SetAnchored(Vector2.Zero, new Vector2(x - Bounds.X, y - Bounds.Y), new Vector2(width, height));

				cursor += horizontal ? width : height;
				cursor += spacing;
			}
		}
		finally
		{
			_layingOut = false;
		}
	}
}