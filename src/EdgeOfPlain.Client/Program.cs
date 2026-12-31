using System;
using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Client.Mods;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Client.Scenes;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Mods.Loading;
using Microsoft.Extensions.Logging;
using SFML.System;
using Zio;

namespace EdgeOfPlain.Client;

public static class Program
{
	private static string DataDirectory
		=> Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "EdgeOfPlain");

	private static string ModDirectory => Path.Combine(AppContext.BaseDirectory, "Mods");

	private static void Main(string[] args)
	{
		var (safeMode, skippedMods) = ParseArguments(args);

		LogUtils.Logger(typeof(Program)).LogInformation("Edge of Plain starting.");
		LogUtils.Logger(typeof(Program)).LogInformation(
			"Launch options: safe mode {SafeMode}; skipped mod(s): {SkippedMods}",
			safeMode,
			skippedMods.Length == 0 ? "none" : string.Join(", ", skippedMods));

		var preset = WindowPresets.All[0];
		using var window = new GameWindow(preset.Width, preset.Height, "Edge of Plain");
		var runner = new WindowRunner();
		SfmlInput.Attach(window, runner.Input);

		using var fonts = new UiFonts();
		using var ui = new UiSurface(new Vector2u((uint)window.Size.Width, (uint)window.Size.Height));
		using var client = new ClientContext(window, fonts, window.Target, ui, window.Target, runner.Events);
		client.Themes.LoadFrom(ClientAssets.Resources);

		var initialScene = CreateStartupScene(client, safeMode, skippedMods);

		try
		{
			runner.RunWithEventPump(window, initialScene);
		}
		finally
		{
			LogUtils.Logger(typeof(Program)).LogInformation("Edge of Plain exited.");
		}
	}

	private static LoadingScene CreateStartupScene(ClientContext client, bool safeMode, string[] skippedMods)
		=> new(
			client,
			progress => LoadSession(client, safeMode, skippedMods, progress),
			() => new MainMenu(client),
			TimeSpan.FromSeconds(1));

	private static void LoadSession(
		ClientContext client,
		bool safeMode,
		string[] skippedMods,
		Action<string> progress)
	{
		progress("Loading…");
		LoadSession(
			client,
			new EngineHostOptions
			{
				BaseAssets = BaseAssets.CreateRuntimeContent(),
				AdditionalNamespaces = new Dictionary<string, IFileSystem>
				{
					[ClientAssets.Namespace] = ClientAssets.Resources,
				},
				DataDirectory = DataDirectory,
				ModDirectory = ModDirectory,
				BuiltInMods = [new BaseMod()],
				SharedAssemblies = ["EdgeOfPlain.Client.Api", "EdgeOfPlain.Content.Base", "EdgeOfPlain.Net"],
				LoadModPackages = !safeMode,
				SkippedModIds = skippedMods,
				GameVersion = Globals.GameVersion,
				ConfigureAssets = static (assets, _) =>
				{
					assets.TryRegister(ImageOperatorBuilder.Build);
					assets.TryRegister(TextureOperatorBuilder.Build);
					assets.TryRegister(ShaderOperatorBuilder.Build);
					assets.TryRegister(FontOperatorBuilder.Build);
				},
				ConfigureResourcePipeline = (pipeline, files, assets, _) =>
				{
					TextureLoader.Register(pipeline, files, assets, client.Assets);
					pipeline.TryRegister("Map", directory => TextureLoader.Load(directory, files, assets, client.Assets));
					ThemeLoader.Register(pipeline, client.Themes, assets);
					client.Shaders.Register(pipeline);
				},
				Progress = progress,
			},
			session =>
			{
				var logScope = LogUtils.InitFileSystem(session.Files.Root);
				try
				{
					client.Themes.ResolveInheritance();
					client.AttachLogScope(logScope);
				}
				catch
				{
					logScope.Dispose();
					throw;
				}
			});
	}

	internal static void LoadSession(
		ClientContext client,
		EngineHostOptions options,
		Action<EngineSession>? configureAfterLoad = null)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(options);

		var session = EngineHost.Load(options);
		ClientModSession? clientMods = null;
		var attached = false;
		try
		{
			configureAfterLoad?.Invoke(session);
			clientMods = ClientModHost.Load(client, session, builtInMods: [new BaseClientMod()], strict: options.StrictModLoading);
			client.AttachSession(session, clientMods);
			attached = true;
			LogUtils.Logger(typeof(Program)).LogInformation(
				"Content loading finished: {Loaded} of {Packages} mod packages loaded; {ClientMods} client mod(s) initialized.",
				session.LoadedMods.Count, session.Packages.Count, clientMods.LoadedMods.Count);
		}
		finally
		{
			if (!attached)
			{
				clientMods?.Dispose();
				session.Dispose();
			}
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
				LogUtils.Logger(typeof(Program)).LogWarning(
					"Ignoring unknown command line argument '{Argument}'.", argument);
			}
		}

		return (safeMode, [.. skippedMods]);
	}
}
