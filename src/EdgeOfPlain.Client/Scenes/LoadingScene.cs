using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using EdgeOfPlain.Client.Rendering;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.IO;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Mods.Loading;
using FixedMathSharp;
using Microsoft.Extensions.Logging;
using SFML.Graphics;
using SFML.System;

using SfColor = SFML.Graphics.Color;

namespace EdgeOfPlain.Client.Scenes;

public sealed class LoadingScene(
	ClientContext client,
	Action<Action<string>> load,
	Func<IScene> next,
	TimeSpan? hold = null)
	: Scene
{
	private const int ErrorTextSize = 18;
	private const int MaxErrorLineLength = 96;

	private static readonly ColorF _background = new(16, 17, 21, 255);

	private readonly ClientContext _client = client ?? throw new ArgumentNullException(nameof(client));
	private readonly Action<Action<string>> _load = load ?? throw new ArgumentNullException(nameof(load));
	private readonly Func<IScene> _next = next ?? throw new ArgumentNullException(nameof(next));
	private readonly UiFonts _fonts = client.Fonts;
	private readonly IUiSurface _ui = client.Ui;

	private SceneContext? _context;
	private Text? _text;
	private Text? _errorText;
	private Task? _loading;
	private Exception? _failure;
	private volatile string _message = "Loading…";
	private Fixed64 _completedAt;
	private bool _completed;
	private bool _switched;

	public TimeSpan Hold { get; } = hold ?? TimeSpan.FromSeconds(1);

	public override string Name => "Loading";

	public override void Enter(SceneContext context)
	{
		_context = context;

		_text = new Text(_fonts.Pixel, _message, 24)
		{
			FillColor = new SfColor(224, 226, 232),
		};

		_loading = Task.Run(() => _load(message => _message = message));
	}

	public override void Update(LogicTime time, IInputState input)
	{
		if (_switched) return;

		if (_failure is not null)
		{
			if (input.WasKeyPressed(Key.Escape)) Environment.Exit(1);
			return;
		}

		if (_loading is null || !_loading.IsCompleted) return;

		if (_loading.IsFaulted)
		{
			Fail(_loading.Exception);
			return;
		}

		if (_client.Shaders.WarmupNext(_client.Assets, out var compiled, out var total))
		{
			_message = $"Compiling shaders {compiled}/{total}…";
			return;
		}

		if (!_completed)
		{
			_completed = true;
			_completedAt = time.TotalSeconds;
			_message = "Success!";
			return;
		}

		if (time.TotalSeconds - _completedAt < (Fixed64)Hold.TotalSeconds) return;

		_switched = true;
		_context!.Scenes.Replace(_next());
	}

	private void Fail(Exception? exception)
	{
		var error = (exception is AggregateException aggregate ? aggregate.GetBaseException() : exception)
			?? new InvalidOperationException("Loading the game content failed.");
		_failure = error;
		_message = "Loading failed";

		LogUtils.Logger(typeof(LoadingScene)).LogError(
			"Loading the game content failed: {Error}", error.ToString());

		var lines = new List<string>
		{
			"Edge of Plain failed to load its content.",
			string.Empty,
		};

		if (error is ModLoadException modError)
		{
			lines.Add($"Mod: {modError.ModId ?? "(unknown)"}    Phase: {modError.Phase}");
			if (modError.PackagePath is { } packagePath) lines.Add($"Package: {packagePath}");
			lines.Add(modError.Message);
		}
		else
		{
			lines.Add(error.Message);
		}

		lines.Add(string.Empty);
		lines.Add("Log: " + ResolveLogPath());
		lines.Add(string.Empty);
		lines.Add("Press Esc to exit. Use --safe-mode or --skip-mod <id> to start without a failing mod.");

		_errorText = new Text(_fonts.Pixel, WrapLines(string.Join('\n', lines)), ErrorTextSize)
		{
			FillColor = new SfColor(240, 196, 196),
		};
	}

	private string ResolveLogPath()
		=> _client.Session is { } session && session.Files.Root.TryGetPhysicalPath(LogUtils.CacheFile, out var physical)
			? physical
			: LogUtils.CacheFile.FullName;

	private static string WrapLines(string text)
	{
		var result = new List<string>();

		foreach (var line in text.Split('\n'))
		{
			if (line.Length <= MaxErrorLineLength)
			{
				result.Add(line);
				continue;
			}

			var current = string.Empty;
			foreach (var word in line.Split(' '))
			{
				if (current.Length == 0)
				{
					current = word;
					continue;
				}

				if (current.Length + 1 + word.Length > MaxErrorLineLength)
				{
					result.Add(current);
					current = word;
					continue;
				}

				current += " " + word;
			}

			if (current.Length > 0) result.Add(current);
		}

		return string.Join('\n', result);
	}

	public override void Draw(RenderTime time)
	{
		if (_context is null) return;

		var window = _context.Window;
		var windowSize = new Vector2u((uint)window.Size.Width, (uint)window.Size.Height);
		_ui.Sync(windowSize);

		window.ResetCamera();
		window.Clear(_background);
		_ui.ClearTransparent();

		var size = _ui.SizeF;

		if (_failure is not null)
		{
			if (_errorText is not null) DrawCentered(_errorText, size);
		}
		else if (_text is not null)
		{
			_text.DisplayedString = _message;
			DrawCentered(_text, size);
		}

		_ui.Compose(_client.ScreenTarget);
	}

	private void DrawCentered(Text text, Vector2 size)
	{
		var bounds = text.GetLocalBounds();

		text.Origin = new Vector2f(bounds.Left + bounds.Width / 2f, bounds.Top + bounds.Height / 2f);
		text.Position = new Vector2f(MathF.Round(size.X / 2f), MathF.Round(size.Y / 2f));

		_ui.Draw(text, RenderStates.Default);
	}

	public override void Exit()
	{
		if (_loading is not null)
		{
			try
			{
				_loading.GetAwaiter().GetResult();
			}
			catch
			{
				// Faults are already handled during Update; Exit only drains the background task
				// so ClientContext is never disposed while _load is still running.
			}
		}

		_text?.Dispose();
		_errorText?.Dispose();
	}
}
