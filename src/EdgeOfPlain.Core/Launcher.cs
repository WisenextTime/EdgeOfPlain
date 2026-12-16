using System;
using System.Collections.Generic;
using System.Threading;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Mods.Loading;
using EdgeOfPlain.Core.Framework.Resource;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Utils;
using EdgeOfPlain.Core.Utils.Toml;
using Microsoft.Extensions.Logging;
using Zio;

namespace EdgeOfPlain.Core;

public abstract class Launcher
{
	private static readonly TimeSpan _eventPumpTimeout = TimeSpan.FromMilliseconds(200);
	private bool _initialized;
	private bool _contentLoaded;

	protected abstract IFileSystem BaseAssetsSystem { get; }
	protected abstract string DataDirectory { get; }
	protected abstract string ModDirectory { get; }

	protected ModFileSystem AssetFileSystem { get; } = new();

	protected SceneManager Scenes { get; } = new();
	protected InputState Input { get; } = new();
	protected GameLoop Loop { get; private set; } = null!;

	protected void Init()
	{
		if (_initialized) throw new InvalidOperationException("The launcher has already been initialized.");
		_initialized = true;

		InitFileSystems();
		LogUtils.InitFileSystem();
		InitTomlynConfig();
		InitResourceOperators();

		LogUtils.Logger<Launcher>().LogInformation(
			"Launcher initialized; data directory '{DataDirectory}', mod directory '{ModDirectory}'.",
			DataDirectory, ModDirectory);
	}

	protected virtual void InitTomlynConfig()
	{
		TomlynUtils.RegisterConverter(new Fixed64Converter());
		TomlynUtils.RegisterConverter(new Vector2DConverter());
		TomlynUtils.RegisterConverter(new NineSliceSerializer());
		TomlynUtils.RegisterConverter(new ColorFSerializer());
	}

	protected void LoadContent(Action<string>? progress = null)
	{
		if (!_initialized) throw new InvalidOperationException("Init() must run before LoadContent().");
		if (_contentLoaded) throw new InvalidOperationException("Content has already been loaded.");
		_contentLoaded = true;
		progress?.Invoke("Loading…");
		LogUtils.Logger<Launcher>().LogInformation("Content loading started.");

		ModLoader.Discover(LoadModPackages, SkippedModIds);
		progress?.Invoke($"Loading all {ModLoader.Packages.Count} modpacks…");
		ModLoader.Commit(AssetFileSystem);

		progress?.Invoke($"Already loaded {ModLoader.LoadedMods.Count} modpacks");
		LogUtils.Logger<Launcher>().LogInformation(
			"Content loading finished: {Loaded} of {Packages} mod packages loaded.",
			ModLoader.LoadedMods.Count, ModLoader.Packages.Count);
	}

	protected virtual void InitFileSystems()
	{
		FileIO.Initialize(DataDirectory, ModDirectory);
		AssetFileSystem.RegisterNamespace(ModFileSystem.BaseNamespace, BaseAssetsSystem);
		FileIO.Mount(FileIO.Assets, AssetFileSystem);
	}

	protected virtual void InitResourceOperators()
	{
		AssetsManager.RegisterResourceOperator(TextOperatorBuilder.Build);
		AssetsManager.RegisterResourceOperator(BufferOperatorBuilder.Build);
		AssetsManager.RegisterResourceOperator(TextureAtlasOperatorBuilder.Build);
		AssetsManager.RegisterResourceOperator(MapOperatorBuilder.Build);
	}

	protected virtual ColorF ClearColor => ColorF.Black;

	protected virtual bool PumpsEventsInLoop => true;

	protected virtual bool LoadModPackages => true;

	protected virtual IReadOnlyCollection<string> SkippedModIds => [];

	protected abstract IScene CreateInitialScene();

	protected virtual ITimeSource CreateTimeSource() => new StopwatchTimeSource();

	protected void Launch(IGameWindow window)
	{
		ArgumentNullException.ThrowIfNull(window);

		Loop = new GameLoop(CreateTimeSource());
		Scenes.Attach(window);
		Scenes.Push(CreateInitialScene());
		var previousSize = window.Size;

		try
		{
			while (window.IsOpen)
			{
				Input.BeginFrame();

				if (PumpsEventsInLoop)
				{
					window.PollEvents();
					Input.ApplyPending();
				}

				var size = window.Size;
				if (size != previousSize)
				{
					EventBus.Publish(new WindowResizedEvent(previousSize, size));
					previousSize = size;
				}

				Loop.BeginFrame();

				Scenes.HandleInput(Input);
				while (Loop.TryStep(out var time)) Scenes.Update(time, Input);

				window.Clear(ClearColor);
				Scenes.Draw(Loop.RenderTime);
				window.Present();
			}

			LogUtils.Logger<Launcher>().LogInformation("Game loop exited.");
		}
		catch(Exception e)
		{
			LogUtils.Logger<Launcher>().LogError("{Error}", e.ToString());
			throw;
		}
	}

	protected void LaunchWithEventPump(IGameWindow window)
	{
		ArgumentNullException.ThrowIfNull(window);

		Exception? failure = null;
		var completed = 0;

		window.DeactivateContext();

		var game = new Thread(() =>
		{
			try
			{
				window.ActivateContext();
				Launch(window);
			}
			catch(Exception e)
			{
				failure = e;
			}
			finally
			{
				Volatile.Write(ref completed, 1);
			}
		})
		{
			IsBackground = true,
			Name = "game-loop",
		};
		game.Start();
		while (window.IsOpen && Volatile.Read(ref completed) == 0) window.WaitForEvents(_eventPumpTimeout);
		game.Join();

		if (failure is not null) throw new AggregateException("The game loop terminated with an error.", failure);
	}
}
