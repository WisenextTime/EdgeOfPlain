using System;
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

	private static void Main()
	{
		LogUtils.Logger<Program>().LogInformation("Edge of Plain starting.");

		var launcher = new Program();
		var preset = WindowPresets.All[0];
		using var window = new GameWindow(preset.Width, preset.Height, "Edge of Plain");

		SfmlInput.Attach(window, launcher.Input);

		launcher.Init();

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

	public void RunWithEventPump(IGameWindow window) => LaunchWithEventPump(window);

	protected override IScene CreateInitialScene()
		=> new LoadingScene(
			LoadContent,
			static () => new TestMultiplayerScene(),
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