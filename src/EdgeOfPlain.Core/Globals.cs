using System;
using System.Globalization;

namespace EdgeOfPlain.Core;

public static class Globals
{
	public static Version GameVersion => new(1, 0, 0);

	public static CultureInfo Language { get; internal set; } = CultureInfo.CurrentCulture;

	public static string PlayerName
	{
		get;
		set
		{
			if (string.IsNullOrWhiteSpace(value))
				throw new ArgumentException("Player name must not be empty.", nameof(value));
			field = value;
		}
	} = "Player";
}
