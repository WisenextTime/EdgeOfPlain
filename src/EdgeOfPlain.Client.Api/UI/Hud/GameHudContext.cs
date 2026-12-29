using System;
using System.Collections.Generic;
using EdgeOfPlain.Client.Api.Mods;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Scenes;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods.Loading;

namespace EdgeOfPlain.Client.Api.UI.Hud;

public sealed class GameHudContext
{
	public GameHudContext(
		IClientHost client,
		IMatchSessionView match,
		SceneContext? sceneContext,
		UiRoot root,
		UiElement hudContainer,
		ISpriteBatch? sprites,
		string? hudKey,
		UiTheme? theme = null,
		IReadOnlyList<UnitId>? selectedUnits = null)
	{
		Client = client ?? throw new ArgumentNullException(nameof(client));
		Match = match ?? throw new ArgumentNullException(nameof(match));
		SceneContext = sceneContext;
		Root = root ?? throw new ArgumentNullException(nameof(root));
		HudContainer = hudContainer ?? throw new ArgumentNullException(nameof(hudContainer));
		Sprites = sprites;
		HudKey = hudKey;
		Theme = theme;
		SelectedUnits = selectedUnits ?? [];
	}

	public IClientHost Client { get; }

	public IMatchSessionView Match { get; }

	public SceneContext? SceneContext { get; }

	public UiRoot Root { get; }

	public UiElement HudContainer { get; }

	public ISpriteBatch? Sprites { get; }

	public string? HudKey { get; }

	public UiTheme? Theme { get; internal set; }

	public EngineSession? Session => Client.Session;

	public GameContent Content => Match.Content;

	public GameCore? Core => Match.Core;

	public GameWorld? World => Match.World;

	public int? LocalPlayerId => Match.LocalPlayerId;

	public string? LocalPlayerName => Match.LocalPlayerName;

	public int? LocalTeam => Match.LocalTeam;

	public PlayerData? LocalPlayer => Match.LocalPlayer;

	public FactionDef? LocalFaction => Match.LocalFaction;

	public IReadOnlyList<MatchPlayerInfo> Players => Match.Players;

	public IReadOnlyList<UnitId> SelectedUnits { get; }

	public void SubmitCommand<TCommand>(in TCommand command) where TCommand : struct, INetworkCommand
		=> Match.SubmitCommand(in command);

	public void LoadXmlIntoHud(string assetPath, UiBindings? bindings = null, UiTheme? theme = null)
		=> Client.UiXml.LoadAssetInto(HudContainer, assetPath, bindings, theme ?? Theme, Sprites);
}
