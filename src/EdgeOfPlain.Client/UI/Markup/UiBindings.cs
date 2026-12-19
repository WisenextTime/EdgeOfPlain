using System;
using System.Collections.Generic;
using EdgeOfPlain.Client.UI.Widgets.Buttons;

namespace EdgeOfPlain.Client.UI.Markup;

public sealed class UiBindings
{
	private readonly Dictionary<string, Action<UiButtonBase>> _clickHandlers =
		new(StringComparer.OrdinalIgnoreCase);

	public UiBindings OnClick(string name, Action handler)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(handler);

		_clickHandlers[name] = _ => handler();
		return this;
	}

	public UiBindings OnClick(string name, Action<UiButtonBase> handler)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(handler);

		_clickHandlers[name] = handler;
		return this;
	}

	public bool TryBindClick(string name, UiButtonBase button)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(button);

		if (!_clickHandlers.TryGetValue(name, out var handler)) return false;

		button.Clicked += handler;
		return true;
	}

	public void Clear() => _clickHandlers.Clear();
}
