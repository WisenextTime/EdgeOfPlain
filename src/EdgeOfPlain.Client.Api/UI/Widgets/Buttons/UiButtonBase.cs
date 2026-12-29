using System;
using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;

namespace EdgeOfPlain.Client.Api.UI.Widgets.Buttons;

public abstract class UiButtonBase : UiElement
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

	private void AddTextChild(Label label)
	{
		label.SetStretch(Vector2.Zero);
		label.Layer = Layer;

		Add(label);
	}
}