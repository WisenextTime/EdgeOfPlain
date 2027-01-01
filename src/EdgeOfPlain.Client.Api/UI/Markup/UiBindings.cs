using System;
using System.Collections.Generic;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;

namespace EdgeOfPlain.Client.Api.UI.Markup;

public sealed class UiBindings
{
	private readonly Dictionary<string, Action<UiButtonBase>> _clickHandlers =
		new(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, Action<UiToggleBase, bool>> _toggleHandlers =
		new(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, Action<Dropdown, int>> _selectHandlers =
		new(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, Action<Minimap, MinimapInteraction>> _minimapNavigateHandlers =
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

	public UiBindings OnToggle(string name, Action<bool> handler)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(handler);

		_toggleHandlers[name] = (_, isChecked) => handler(isChecked);
		return this;
	}

	public UiBindings OnToggle(string name, Action<UiToggleBase, bool> handler)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(handler);

		_toggleHandlers[name] = handler;
		return this;
	}

	public UiBindings OnSelect(string name, Action<int> handler)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(handler);

		_selectHandlers[name] = (_, index) => handler(index);
		return this;
	}

	public UiBindings OnSelect(string name, Action<Dropdown, int> handler)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(handler);

		_selectHandlers[name] = handler;
		return this;
	}

	public UiBindings OnMinimapNavigate(string name, Action<MinimapInteraction> handler)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(handler);

		_minimapNavigateHandlers[name] = (_, interaction) => handler(interaction);
		return this;
	}

	public UiBindings OnMinimapNavigate(string name, Action<Minimap, MinimapInteraction> handler)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(handler);

		_minimapNavigateHandlers[name] = handler;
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

	public bool TryBindToggle(string name, UiToggleBase toggle)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(toggle);

		if (!_toggleHandlers.TryGetValue(name, out var handler)) return false;

		toggle.CheckedChanged += handler;
		return true;
	}

	public bool TryBindSelect(string name, Dropdown dropdown)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(dropdown);

		if (!_selectHandlers.TryGetValue(name, out var handler)) return false;

		dropdown.SelectionChanged += handler;
		return true;
	}

	public bool TryBindMinimapNavigate(string name, Minimap minimap)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(minimap);

		if (!_minimapNavigateHandlers.TryGetValue(name, out var handler)) return false;

		minimap.Navigated += handler;
		return true;
	}

	public void Clear()
	{
		_clickHandlers.Clear();
		_toggleHandlers.Clear();
		_selectHandlers.Clear();
		_minimapNavigateHandlers.Clear();
	}
}
