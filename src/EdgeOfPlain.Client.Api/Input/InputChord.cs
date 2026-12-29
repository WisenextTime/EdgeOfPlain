using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Framework.Input;

namespace EdgeOfPlain.Client.Api.Input;

public enum InputDeviceKind
{
	Keyboard,
	Mouse,
}

public readonly record struct InputChord(
	InputDeviceKind Device,
	Key Key,
	MouseButton MouseButton,
	KeyModifiers Modifiers = KeyModifiers.None)
{
	public static InputChord FromKey(Key key, KeyModifiers modifiers = KeyModifiers.None)
	{
		if (key == Key.Unknown)
			throw new ArgumentOutOfRangeException(nameof(key), key, "Key.Unknown cannot be bound.");

		return new InputChord(InputDeviceKind.Keyboard, key, default, modifiers);
	}

	public static InputChord FromMouse(MouseButton button, KeyModifiers modifiers = KeyModifiers.None)
		=> new(InputDeviceKind.Mouse, Key.Unknown, button, modifiers);

	public static KeyModifiers ReadModifiers(IInputState input, Key? excludeKey = null)
	{
		ArgumentNullException.ThrowIfNull(input);

		var modifiers = KeyModifiers.None;

		if (excludeKey is not (Key.LControl or Key.RControl) &&
		    (input.IsKeyDown(Key.LControl) || input.IsKeyDown(Key.RControl)))
			modifiers |= KeyModifiers.Control;

		if (excludeKey is not (Key.LShift or Key.RShift) &&
		    (input.IsKeyDown(Key.LShift) || input.IsKeyDown(Key.RShift)))
			modifiers |= KeyModifiers.Shift;

		if (excludeKey is not (Key.LAlt or Key.RAlt) &&
		    (input.IsKeyDown(Key.LAlt) || input.IsKeyDown(Key.RAlt)))
			modifiers |= KeyModifiers.Alt;

		if (excludeKey is not (Key.LSystem or Key.RSystem) &&
		    (input.IsKeyDown(Key.LSystem) || input.IsKeyDown(Key.RSystem)))
			modifiers |= KeyModifiers.System;

		return modifiers;
	}

	public bool IsTriggered(IInputState input, InputTrigger trigger)
	{
		ArgumentNullException.ThrowIfNull(input);

		bool active;
		KeyModifiers activeModifiers;

		if (Device == InputDeviceKind.Keyboard)
		{
			if (Key == Key.Unknown) return false;
			active = trigger switch
			{
				InputTrigger.Pressed => input.WasKeyPressed(Key),
				InputTrigger.Held => input.IsKeyDown(Key),
				InputTrigger.Released => input.WasKeyReleased(Key),
				_ => false,
			};
			if (!active) return false;
			activeModifiers = ReadModifiers(input, Key);
		}
		else
		{
			active = trigger switch
			{
				InputTrigger.Pressed => input.WasMouseButtonPressed(MouseButton),
				InputTrigger.Held => input.IsMouseButtonDown(MouseButton),
				InputTrigger.Released => input.WasMouseButtonReleased(MouseButton),
				_ => false,
			};
			if (!active) return false;
			activeModifiers = ReadModifiers(input);
		}

		if (trigger == InputTrigger.Released && Modifiers != KeyModifiers.None)
			return (activeModifiers & Modifiers) == Modifiers || activeModifiers == KeyModifiers.None;

		return activeModifiers == Modifiers;
	}

	public override string ToString()
	{
		var parts = new List<string>(5);
		if (Modifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
		if (Modifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
		if (Modifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
		if (Modifiers.HasFlag(KeyModifiers.System)) parts.Add("System");

		parts.Add(Device == InputDeviceKind.Mouse ? $"Mouse.{MouseButton}" : Key.ToString());
		return string.Join('+', parts);
	}

	public static InputChord Parse(string text)
	{
		if (!TryParse(text, out var chord))
			throw new FormatException($"Invalid input chord '{text}'.");

		return chord;
	}

	public static bool TryParse(string? text, out InputChord chord)
	{
		chord = default;
		if (string.IsNullOrWhiteSpace(text)) return false;

		var tokens = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
		if (tokens.Length == 0) return false;

		var modifiers = KeyModifiers.None;
		for (var i = 0; i < tokens.Length - 1; i++)
		{
			switch (tokens[i].ToUpperInvariant())
			{
				case "CTRL" or "CONTROL":
					modifiers |= KeyModifiers.Control;
					break;
				case "SHIFT":
					modifiers |= KeyModifiers.Shift;
					break;
				case "ALT":
					modifiers |= KeyModifiers.Alt;
					break;
				case "SYS" or "SYSTEM" or "SUPER" or "WIN":
					modifiers |= KeyModifiers.System;
					break;
				default:
					return false;
			}
		}

		var target = tokens[^1];
		if (target.StartsWith("Mouse.", StringComparison.OrdinalIgnoreCase))
		{
			var buttonName = target["Mouse.".Length..];
			if (!Enum.TryParse<MouseButton>(buttonName, ignoreCase: true, out var button))
				return false;
			chord = FromMouse(button, modifiers);
			return true;
		}

		if (target.StartsWith("Mouse", StringComparison.OrdinalIgnoreCase) && target.Length > "Mouse".Length)
		{
			var buttonName = target["Mouse".Length..];
			if (Enum.TryParse<MouseButton>(buttonName, ignoreCase: true, out var button))
			{
				chord = FromMouse(button, modifiers);
				return true;
			}
		}

		if (!Enum.TryParse<Key>(target, ignoreCase: true, out var key) || key == Key.Unknown)
			return false;

		chord = FromKey(key, modifiers);
		return true;
	}
}
