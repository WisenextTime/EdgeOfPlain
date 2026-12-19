using System;
using System.Numerics;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.UI.Widgets.Buttons;

public abstract class UiButtonBase : UiElement, IUiXmlElement
{
	private Label _text = new();

	protected UiButtonBase()
	{
		PointerBlockMode = PointerBlockMode.Consume;
		AddTextChild(_text);
	}

	public Label Text
	{
		get => _text;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			if (ReferenceEquals(_text, value)) return;

			Remove(_text);
			_text = value;

			AddTextChild(_text);
		}
	}

	public event Action<UiButtonBase>? Clicked;

	public bool IsPressed { get; private set; }

	protected override bool CapturesPointer => IsPressed;

	protected override bool OnPointer(in PointerInput pointer)
	{
		if (!Enabled)
		{
			IsPressed = false;
			return false;
		}

		if (pointer.Pressed)
		{
			IsPressed = true;

			return true;
		}

		if (pointer.Released && IsPressed)
		{
			IsPressed = false;

			if (IsHovered) Clicked?.Invoke(this);

			return true;
		}

		return IsHovered || IsPressed;
	}

	protected override void OnLayout() => _text.Layer = Layer;

	protected override void OnDraw(ISpriteBatch batch) => DrawButton(batch);

	protected abstract void DrawButton(ISpriteBatch batch);

	public virtual bool TrySetXmlAttribute(string name, string value, in UiXmlContext context)
	{
		switch (name.ToLowerInvariant())
		{
			case "text":
				Text.Text = UiXmlParsers.ResolveText(value);
				return true;
			case "fontsize":
			case "textsize":
				Text.TextSize = UiXmlParsers.ParseInt(value, name);
				return true;
			case "textcolor":
				Text.TextColor = UiXmlParsers.ParseColor(value, name);
				return true;
			case "textoutline":
				Text.Outline = UiXmlParsers.ParseOutline(value, name);
				return true;
			case "textalign":
			case "textalignment":
				Text.TextAlignment = UiXmlParsers.ParseEnum<TextAlignment>(value, name);
				return true;
			case "linespacing":
				Text.LineSpacing = UiXmlParsers.ParseFloat(value, name);
				return true;
			case "onclick":
				context.Bindings?.TryBindClick(value, this);
				return true;
			default:
				return false;
		}
	}

	public virtual bool TrySetXmlInnerText(string text, in UiXmlContext context)
	{
		Text.Text = UiXmlParsers.ResolveText(text);
		return true;
	}

	private void AddTextChild(Label label)
	{
		label.SetStretch(Vector2.Zero);
		label.Layer = Layer;

		Add(label);
	}
}