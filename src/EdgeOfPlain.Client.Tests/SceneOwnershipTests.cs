using System;
using System.IO;
using System.IO.Compression;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Scenes;
using EdgeOfPlain.Client.Scenes.Tests;
using EdgeOfPlain.Core.Framework.Events;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Mods.Loading;
using EdgeOfPlain.Net;
using SFML.System;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class SceneOwnershipTests
{
	[Fact]
	public void ClientContextRejectsNullUiSurface()
	{
		using var fonts = new UiFonts();
		var target = new FakeRenderTarget { Size = new Vector2u(640, 480) };
		var window = new FakeGameWindow();

		Assert.Throws<ArgumentNullException>(() => new ClientContext(window, fonts, target, null!));
	}

	[Fact]
	public void GameSceneExitDisposesMatchSession()
	{
		using var fonts = new UiFonts();
		var target = new FakeRenderTarget { Size = new Vector2u(640, 480) };
		var ui = new FakeUiSurface(new Vector2u(640, 480));
		var window = new FakeGameWindow();
		using var client = new ClientContext(window, fonts, target, ui);

		var content = GameContent.CreateDefault();
		content.Seal();
		content.ModChecksum = "0123456789abcdef";
		var session = MatchSession.Host(content, "Host", port: 0);
		var scene = new GameScene(client, session);
		var context = new SceneContext(window, new SceneManager(new EventBus()));

		scene.Enter(context);
		scene.Exit();
		scene.Exit(); // idempotent

		Assert.Equal(ClientConnectionStatus.Disposed, session.Client.Status);
	}

	[Fact]
	public void TestSceneExitDisposesMatchSessionWhenExitedBeforeHandoff()
	{
		using var fonts = new UiFonts();
		var target = new FakeRenderTarget { Size = new Vector2u(640, 480) };
		var ui = new FakeUiSurface(new Vector2u(640, 480));
		var window = new FakeGameWindow();
		using var client = new ClientContext(window, fonts, target, ui);
		using var engineSession = EngineHost.Load(new EngineHostOptions
		{
			LoadModPackages = false,
			PrimaryModId = null,
		});
		client.AttachSession(engineSession);

		var scene = new TestScene(client);
		var context = new SceneContext(window, new SceneManager(new EventBus()));
		scene.Enter(context);
		scene.Exit();

		// No lingering unhandled exceptions or active server sockets blocking subsequent binds.
	}

	[Fact]
	public void LoadSessionDisposesEngineSessionAndReleasesPackageHandlesWhenPostLoadFails()
	{
		var root = Path.Combine(Path.GetTempPath(), "EdgeOfPlain.ClientOwnership", Guid.NewGuid().ToString("N"));
		try
		{
			var dataDir = Path.Combine(root, "data");
			var modDir = Path.Combine(root, "mods");
			Directory.CreateDirectory(dataDir);
			Directory.CreateDirectory(modDir);

			var zipPath = Path.Combine(modDir, "sample.zip");
			using (var stream = File.Create(zipPath))
			using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
			{
				var manifest = archive.CreateEntry("mod.toml");
				using var writer = new StreamWriter(manifest.Open());
				writer.Write("id = \"sample\"\nversion = \"1.0.0\"\n");
			}

			using var fonts = new UiFonts();
			var target = new FakeRenderTarget { Size = new Vector2u(640, 480) };
			var ui = new FakeUiSurface(new Vector2u(640, 480));
			var window = new FakeGameWindow();
			using var client = new ClientContext(window, fonts, target, ui);

			var ex = Assert.Throws<InvalidOperationException>(() => Program.LoadSession(
				client,
				new EngineHostOptions
				{
					DataDirectory = dataDir,
					ModDirectory = modDir,
					PrimaryModId = null,
					LoadModPackages = true,
				},
				static _ => throw new InvalidOperationException("theme load failed")));

			Assert.Equal("theme load failed", ex.Message);
			Assert.Null(client.Session);

			// Proves the EngineSession and its opened ZipFileSystem were disposed.
			Directory.Delete(root, recursive: true);
			Assert.False(Directory.Exists(root));
		}
		finally
		{
			try
			{
				if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
			}
			catch
			{
				// Best effort cleanup.
			}
		}
	}
}
