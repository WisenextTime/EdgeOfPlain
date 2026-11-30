namespace EdgeOfPlain.Client.Rendering
{
	public readonly record struct WindowPreset(string Name, uint Width, uint Height);

	public static class WindowPresets
	{
		public static readonly WindowPreset[] All =
		[
			new("720p", 1280, 720),
			new("1080p", 1920, 1080),
			new("1440p", 2560, 1440),
			new("2160p", 3840, 2160),
		];
	}
}
