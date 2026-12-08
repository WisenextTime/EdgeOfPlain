using System;
using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Shaders;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Client.Scenes;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Core;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Resource;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Utils;
using Microsoft.Extensions.Logging;
using SFML.System;
using Tomlyn;
using Zio;

namespace EdgeOfPlain.Client;

public class Program : Launcher
{
	private bool _safeMode;
	private readonly HashSet<string> _skippedModIds = new(StringComparer.OrdinalIgnoreCase);

	protected override bool LoadModPackages => !_safeMode;

	protected override IReadOnlyCollection<string> SkippedModIds => _skippedModIds;

	protected override void InitResourceOperators()
	{
		base.InitResourceOperators();
		AssetsManager.RegisterResourceOperator(ImageOperatorBuilder.Build);
		AssetsManager.RegisterResourceOperator(TextureOperatorBuilder.Build);
		AssetsManager.RegisterResourceOperator(ShaderOperatorBuilder.Build);
		AssetsManager.RegisterResourceOperator(FontOperatorBuilder.Build);

		TextureLoader.Register();
		ShaderLoader.Register();
	}

	private static void Main(string[] args)
	{
		var (safeMode, skippedMods) = ParseArguments(args);

		LogUtils.Logger<Program>().LogInformation("Edge of Plain starting.");

		var launcher = new Program { _safeMode = safeMode };
		launcher._skippedModIds.UnionWith(skippedMods);

		var preset = WindowPresets.All[0];
		using var window = new GameWindow(preset.Width, preset.Height, "Edge of Plain");

		SfmlInput.Attach(window, launcher.Input);

		launcher.Init();
		LogUtils.Logger<Program>().LogInformation(
			"Launch options: safe mode {SafeMode}; skipped mod(s): {SkippedMods}",
			launcher._safeMode,
			launcher._skippedModIds.Count == 0 ? "none" : string.Join(", ", launcher._skippedModIds));

		using var fonts = new UiFonts();
		using var ui = new UiSurface(new Vector2u((uint)window.Size.Width, (uint)window.Size.Height));
		GameContext.Initialize(window, fonts, window.Target, ui, window.Target);
		LoadUiThemes();
		try
		{
			launcher.RunWithEventPump(window);
		}
		finally
		{
			ClientAssetsManager.Dispose();
			LogUtils.Logger<Program>().LogInformation("Edge of Plain exited.");
		}
	}

	private static (bool SafeMode, string[] SkippedMods) ParseArguments(string[] args)
	{
		var safeMode = false;
		var skippedMods = new List<string>();

		for (var i = 0; i < args.Length; i++)
		{
			var argument = args[i];

			if (argument is "--safe-mode" or "-safe")
			{
				safeMode = true;
			}
			else if (argument.StartsWith("--skip-mod=", StringComparison.Ordinal))
			{
				skippedMods.Add(argument["--skip-mod=".Length..]);
			}
			else if (argument is "--skip-mod" && i + 1 < args.Length)
			{
				skippedMods.Add(args[++i]);
			}
			else
			{
				LogUtils.Logger<Program>().LogWarning(
					"Ignoring unknown command line argument '{Argument}'.", argument);
			}
		}

		return (safeMode, [.. skippedMods]);
	}

	public void RunWithEventPump(IGameWindow window) => LaunchWithEventPump(window);

	protected override IScene CreateInitialScene()
		=> new LoadingScene(
			LoadContent,
			static () => new MainMenu(),
			GameContext.Fonts,
			GameContext.Ui,
			TimeSpan.FromSeconds(1));

	protected override IFileSystem BaseAssetsSystem => CoreAssets.Content;
	protected override string DataDirectory
		=> Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "EdgeOfPlain");
	protected override string ModDirectory => Path.Combine(AppContext.BaseDirectory, "Mods");

	private static void LoadUiThemes()
	{
		const string basePath = "/assets/base/Themes/";

		TomlynUtils.RegisterConverter(new ColorFSerializer());
		TomlynUtils.RegisterConverter(new NineSliceSerializer());

		LoadTheme("default");
		return;

		void LoadTheme(string name)
		{
			var text = AssetsManager.LoadResource<string>(basePath + "default.toml");
			var theme = TomlSerializer.Deserialize<UiTheme>(text, TomlynUtils.Options);
			if(theme != null) UiTheme.AddTheme(name, theme);
		}
	}
}
