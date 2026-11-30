using System;
using System.Numerics;

namespace EdgeOfPlain.Client.UI.Layouts
{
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

	public sealed class LinearLayout : UiElement
	{
		public LayoutDirection Direction { get; set; } = LayoutDirection.Horizontal;

		public float Spacing { get; set; } = 8f;

		public float PaddingLeft { get; set; }

		public float PaddingTop { get; set; }

		public float PaddingRight { get; set; }

		public float PaddingBottom { get; set; }

		public MainAxisAlignment MainAxisAlignment { get; set; } = MainAxisAlignment.Start;

		public CrossAxisAlignment CrossAxisAlignment { get; set; } = CrossAxisAlignment.Start;

		protected override void OnLayout()
		{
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
				child.Layout(Bounds);

				cursor += horizontal ? width : height;
				cursor += spacing;
			}
		}
	}
}
