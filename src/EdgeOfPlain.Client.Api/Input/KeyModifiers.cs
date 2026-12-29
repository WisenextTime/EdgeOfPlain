using System;

namespace EdgeOfPlain.Client.Api.Input;

[Flags]
public enum KeyModifiers
{
	None = 0,
	Control = 1 << 0,
	Shift = 1 << 1,
	Alt = 1 << 2,
	System = 1 << 3,
}
