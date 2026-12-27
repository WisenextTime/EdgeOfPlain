using System;
using EdgeOfPlain.Client.UI.Markup;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Logging;
using EdgeOfPlain.Core.Framework.Time;
using Microsoft.Extensions.Logging;

namespace EdgeOfPlain.Client.UI.Hud;

public abstract class XmlGameHud : IGameHud
{
	private UiDevHotReloader? _hotReloader;
	private UiBindings _bindings = new();

	protected abstract string DocumentPath { get; }

	protected virtual string? ThemeName => null;

	protected UiBindings Bindings => _bindings;

	public void Build(GameHudContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		Reload(context);
		_hotReloader?.Dispose();
		_hotReloader = UiDevHotReloader.TryCreate(DocumentPath);
	}

	public void Update(GameHudContext context, LogicTime time)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (_hotReloader?.Poll() == true)
		{
			try
			{
				Reload(context);
				LogUtils.Logger(GetType()).LogInformation("Hot-reloaded HUD document '{Path}'.", DocumentPath);
			}
			catch (Exception ex)
			{
				LogUtils.Logger(GetType()).LogError(
					"Failed to hot-reload HUD document '{Path}': {Error}", DocumentPath, ex.Message);
			}
		}

		OnUpdate(context, time);
	}

	public bool HandleInput(GameHudContext context, IInputState input)
		=> OnHandleInput(context, input);

	public virtual void OnWorldSynchronized(GameHudContext context) { }

	protected virtual void ConfigureBindings(GameHudContext context, UiBindings bindings) { }

	protected virtual void OnHudLoaded(GameHudContext context, UiElement container) { }

	protected virtual void OnUpdate(GameHudContext context, LogicTime time) { }

	protected virtual bool OnHandleInput(GameHudContext context, IInputState input) => false;

	private void Reload(GameHudContext context)
	{
		UiTheme? theme = context.Theme;
		if (!string.IsNullOrWhiteSpace(ThemeName) && context.Client.Themes.TryGet(ThemeName, out var resolved))
		{
			theme = resolved;
			context.Theme = resolved;
		}

		var nextBindings = new UiBindings();
		ConfigureBindings(context, nextBindings);

		context.LoadXmlIntoHud(DocumentPath, nextBindings, theme);
		_bindings = nextBindings;

		if (context.Root.Viewport.X > 0f && context.Root.Viewport.Y > 0f)
			context.HudContainer.Layout(context.Root.Bounds);

		OnHudLoaded(context, context.HudContainer);
	}

	public virtual void Dispose()
	{
		_hotReloader?.Dispose();
		_hotReloader = null;
		GC.SuppressFinalize(this);
	}
}

public sealed class AssetXmlGameHud : XmlGameHud
{
	public AssetXmlGameHud(string documentPath, string? themeName = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
		DocumentPath = documentPath;
		ThemeName = themeName;
	}

	protected override string DocumentPath { get; }

	protected override string? ThemeName { get; }
}
