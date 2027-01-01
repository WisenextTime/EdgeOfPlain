using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Api.Rendering;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Client.Scenes.Tests;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.UI;
using EdgeOfPlain.Client.Api.UI.Layouts;
using EdgeOfPlain.Client.Api.UI.Markup;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Net;
using Zio;

namespace EdgeOfPlain.Client.Scenes;

public class SkirmishRoom : UiScene
{
	private const float RowHeight = 46f;
	private const int MaxSelectableTeams = 8;

	private static readonly ColorF _cyanAccent = new(60, 211, 255, 255);
	private static readonly ColorF _mutedText = new(143, 164, 188, 255);
	private static readonly ColorF _statusText = new(182, 200, 218, 255);
	private static readonly ColorF _errorText = new(255, 118, 118, 255);

	private readonly ClientContext _client;
	private readonly SessionContext _sessionContext;
	private readonly MatchSession _session;
	private readonly List<UPath> _mapPaths = [];
	private readonly HashSet<string> _pendingAutoBalanceAi = new(StringComparer.Ordinal);

	private bool _started;
	private bool _mapsDiscovered;
	private bool _teamsLocked;
	private bool _autoBalance = true;
	private bool _fogOfWarEnabled = true;
	private bool _sandboxMode;
	private int _nextAiIndex = 1;
	private int _selectedMapIndex;
	private Map? _selectedMap;
	private string? _lastUiStateKey;
	private string? _lastDisconnectReason;
	private string _statusMessage;
	private ColorF _statusColor = _statusText;

	private Label? _roomSubtitle;
	private Label? _playerCountLabel;
	private Panel? _modStatusBadge;
	private Label? _modStatusLabel;
	private ScrollView? _playerScrollView;
	private LinearLayout? _playerList;
	private TextureButton? _addAiButton;
	private TextureButton? _shuffleTeamsButton;
	private TextureButton? _prevMapButton;
	private TextureButton? _nextMapButton;
	private Label? _mapNameLabel;
	private MapPreview? _mapPreview;
	private Label? _mapMetaLabel;
	private Label? _maxPlayersValue;
	private Label? _modeValue;
	private Switch? _lockTeamsSwitch;
	private Switch? _autoBalanceSwitch;
	private Switch? _fogOfWarSwitch;
	private Switch? _sandboxModeSwitch;
	private Label? _statusLabel;
	private TextureButton? _startButton;

	public SkirmishRoom(ClientContext client, SessionContext context) : base(client)
	{
		_client = client;
		_sessionContext = context;
		_session = context.Type switch
		{
			SessionType.Host => MatchSession.Host(_client.RequiredSession.Content, context.PlayerName, context.GetPort()),
			SessionType.Client => MatchSession.Join(_client.RequiredSession.Content, context.PlayerName, context.Address,
				context.GetPort()),
			SessionType.Single => MatchSession.Host(_client.RequiredSession.Content, context.PlayerName, 0, local: true),
			_ => throw new ArgumentOutOfRangeException(nameof(context)),
		};
		_statusMessage = Localize("room-status-ready");
	}

	protected override string UiDocumentPath => "/assets/client/UI/skirmishRoom.ui.xml";

	protected override void ConfigureBindings(UiBindings bindings)
	{
		bindings
			.OnClick("back", OnBackOrLeave)
			.OnClick("leave", OnBackOrLeave)
			.OnClick("addAi", OnAddAi)
			.OnClick("shuffleTeams", OnShuffleTeams)
			.OnClick("prevMap", OnPrevMap)
			.OnClick("nextMap", OnNextMap)
			.OnClick("start", OnStart)
			.OnToggle("toggleLockTeams", OnToggleLockTeams)
			.OnToggle("toggleAutoBalance", OnToggleAutoBalance)
			.OnToggle("toggleFogOfWar", OnToggleFogOfWar)
			.OnToggle("toggleSandboxMode", OnToggleSandboxMode);
	}

	protected override void OnUiLoaded(UiRoot ui)
	{
		_roomSubtitle = ui.Find<Label>("roomSubtitle");
		_playerCountLabel = ui.Find<Label>("playerCountLabel");
		_modStatusBadge = ui.Find<Panel>("modStatusBadge");
		_modStatusLabel = ui.Find<Label>("modStatusLabel");
		_playerScrollView = ui.Find<ScrollView>("playerScrollView");
		_playerList = ui.Find<LinearLayout>("playerList");
		_addAiButton = ui.Find<TextureButton>("addAiButton");
		_shuffleTeamsButton = ui.Find<TextureButton>("shuffleTeamsButton");
		_prevMapButton = ui.Find<TextureButton>("prevMapButton");
		_nextMapButton = ui.Find<TextureButton>("nextMapButton");
		_mapNameLabel = ui.Find<Label>("mapNameLabel");
		_mapPreview = ui.Find<MapPreview>("mapPreview");
		_mapMetaLabel = ui.Find<Label>("mapMetaLabel");
		_maxPlayersValue = ui.Find<Label>("maxPlayersValue");
		_modeValue = ui.Find<Label>("modeValue");
		_lockTeamsSwitch = ui.Find<Switch>("lockTeamsSwitch");
		_autoBalanceSwitch = ui.Find<Switch>("autoBalanceSwitch");
		_fogOfWarSwitch = ui.Find<Switch>("fogOfWarSwitch");
		_sandboxModeSwitch = ui.Find<Switch>("sandboxModeSwitch");
		_statusLabel = ui.Find<Label>("statusLabel");
		_startButton = ui.Find<TextureButton>("startButton");

		_lockTeamsSwitch?.SetCheckedSilent(_teamsLocked);
		_autoBalanceSwitch?.SetCheckedSilent(_autoBalance);
		_fogOfWarSwitch?.SetCheckedSilent(_fogOfWarEnabled);
		_sandboxModeSwitch?.SetCheckedSilent(_sandboxMode);

		if (!_mapsDiscovered)
		{
			DiscoverMaps();
			_mapsDiscovered = true;
			LoadSelectedMap();
		}
		else
		{
			ApplySelectedMapUi();
		}

		_lastUiStateKey = null;
		RefreshUi();
	}

	public override void Update(LogicTime time, IInputState input)
	{
		base.Update(time, input);
		_session.Poll();

		if (_session.IsStarted)
		{
			_started = true;
			Context?.Scenes.ReplaceAll(new GameScene(_client, _session));
			return;
		}

		if (_session.Client.RejectionReason is { } reason &&
		    !string.Equals(reason, _lastDisconnectReason, StringComparison.Ordinal))
		{
			_lastDisconnectReason = reason;
			SetStatus(Localize("room-status-disconnected", ("reason", reason)), isError: true);
		}

		ProcessPendingAutoBalance();
		RefreshUiIfChanged();
	}

	public override void Exit()
	{
		base.Exit();
		if (!_started) _session.Dispose();
	}

	private void RefreshUiIfChanged()
	{
		var key = BuildUiStateKey();
		if (string.Equals(key, _lastUiStateKey, StringComparison.Ordinal)) return;

		RefreshUi();
	}

	private void RefreshUi()
	{
		_lastUiStateKey = BuildUiStateKey();

		var room = _session.Client.Room;
		var isAdmin = _session.IsAdministrator;
		var isLobby = room.State == BattleRoomState.Lobby;

		_roomSubtitle?.Text = _sessionContext.Type switch
		{
			SessionType.Host => Localize("room-subtitle-host",
				("address", _sessionContext.Address),
				("port", _sessionContext.GetPort())),
			SessionType.Client => Localize("room-subtitle-client",
				("address", _sessionContext.Address),
				("port", _sessionContext.GetPort())),
			_ => Localize("room-subtitle-single"),
		};

		_playerCountLabel?.Text = Localize("room-player-count",
			("count", room.Count),
			("max", room.Options.MaxPlayers));

		var checksum = _session.Server?.Room.ModChecksum ?? room.ModChecksum;
		var shortChecksum = checksum.Length > 8 ? checksum[..8] : checksum;
		_modStatusLabel?.Text = Localize("room-checksum", ("checksum", shortChecksum));

		_modStatusBadge?.Tooltip = Localize("room-checksum-tooltip", ("checksum", checksum));

		_maxPlayersValue?.Text = room.Options.MaxPlayers.ToString();

		_modeValue?.Text = _sessionContext.Type switch
		{
			SessionType.Host => Localize("room-mode-host"),
			SessionType.Client => Localize("room-mode-client"),
			_ => _sandboxMode ? Localize("room-mode-sandbox") : Localize("room-mode-single"),
		};

		_addAiButton?.Enabled = isAdmin && isLobby && room.Count < room.Options.MaxPlayers;

		_shuffleTeamsButton?.Enabled = isAdmin && isLobby && !_teamsLocked && room.Count > 1;

		_prevMapButton?.Enabled = _mapPaths.Count > 1 && isLobby;

		_nextMapButton?.Enabled = _mapPaths.Count > 1 && isLobby;

		_lockTeamsSwitch?.Enabled = isAdmin && isLobby;

		_autoBalanceSwitch?.Enabled = isAdmin && isLobby;

		_fogOfWarSwitch?.Enabled = isAdmin && isLobby;

		_sandboxModeSwitch?.Enabled = _sessionContext.Type == SessionType.Single && isAdmin && isLobby;

		_startButton?.Enabled = _session.IsHost && isAdmin && isLobby && _selectedMap is not null && room.Count > 0;

		if (_statusLabel is not null)
		{
			_statusLabel.Text = _statusMessage;
			_statusLabel.TextColor = _statusColor;
		}

		RebuildPlayerRows();
	}

	private void RebuildPlayerRows()
	{
		if (_playerList is null) return;

		_playerList.Clear();

		var room = _session.Client.Room;
		var isAdmin = _session.IsAdministrator;
		var isLobby = room.State == BattleRoomState.Lobby;
		var localPlayerId = _session.Client.PlayerId;
		var maxTeamIndex = Math.Max(0, Math.Min(room.Options.MaxPlayers, MaxSelectableTeams) - 1);
		var factions = _client.RequiredSession.Content.Store.All<FactionDef>()
			.OrderBy(static faction => faction.FullId, StringComparer.Ordinal)
			.ToArray();
		_client.Themes.TryGetDefault(out var theme);

		foreach (var player in room.Players)
		{
			var isHost = room.AdministratorId == player.Id;
			var isSelf = localPlayerId == player.Id;
			var row = BuildPlayerRow(player, isHost, isSelf, isAdmin, isLobby, maxTeamIndex, factions, theme);
			_playerList.Add(row);
		}

		_playerScrollView?.RefreshLayout();
	}

	private Panel BuildPlayerRow(
		RoomPlayer player,
		bool isHost,
		bool isSelf,
		bool isAdmin,
		bool isLobby,
		int maxTeamIndex,
		IReadOnlyList<FactionDef> factions,
		UiTheme? theme)
	{
		var row = theme is null ? new Panel() : new Panel(theme);
		row.SetSize(new Vector2(100f, RowHeight));
		if (theme is not null)
		{
			row.Texture = isHost
				? theme.GetTexture(UiThemeKeys.Textures.ButtonHover)
				: theme.GetTexture(UiThemeKeys.Textures.Panel);
			row.NineSlice = theme.GetNineSlice(UiThemeKeys.NineSlices.Panel);
		}

		var playerId = player.Id;

		var nameLabel = new Label
		{
			Text = isHost ? $"★ {player.Name}" : player.Name,
			TextSize = 18,
			TextColor = isHost || isSelf ? _cyanAccent : ColorF.White,
			TextAlignment = TextAlignment.Left,
		};
		nameLabel.SetAnchors(new Vector2(0f, 0f), new Vector2(0.24f, 1f));
		nameLabel.SetOffsets(new Vector2(14f, 0f), new Vector2(-4f, 0f));

		var factionCell = new UiElement();
		factionCell.SetAnchors(new Vector2(0.24f, 0f), new Vector2(0.54f, 1f));
		factionCell.SetOffsets(new Vector2(4f, 0f), new Vector2(-4f, 0f));

		var hasAnyFlag = factions.Any(static faction => !string.IsNullOrWhiteSpace(faction.Flag));
		var currentFaction = player.FactionId is not null
			? _client.RequiredSession.Content.Store.Get<FactionDef>(player.FactionId)
			: null;
		if (currentFaction?.ResolveFlagPath() is { } flagPath)
		{
			var flagImage = new Image { Texture = flagPath, Layer = 1 };
			flagImage.SetAligned(HorizontalAlignment.Left, VerticalAlignment.Center, new Vector2(24f, 24f), new Vector2(4f, 0f));
			factionCell.Add(flagImage);
		}

		var factionDropdown = theme is null ? new Dropdown() : new Dropdown(theme);
		factionDropdown.Name = $"factionDropdown_{player.Id}";
		factionDropdown.TextSize = 15;
		factionDropdown.ItemHeight = 32f;
		factionDropdown.MaxVisibleItems = 6;
		factionDropdown.PlaceholderText = Localize("room-faction-none");
		factionDropdown.SetAnchors(Vector2.Zero, Vector2.One);
		factionDropdown.SetOffsets(new Vector2(hasAnyFlag ? 32f : 4f, 6f), new Vector2(-4f, -6f));

		foreach (var faction in factions)
			factionDropdown.AddItem(ResolveFactionDisplayName(faction), faction.FullId);

		factionDropdown.SelectByValue(player.FactionId, silent: true);
		factionDropdown.Enabled = isLobby && (isSelf || isAdmin) && factions.Count > 0;
		factionDropdown.SelectionChanged += (sender, _) =>
		{
			if (sender.SelectedValue is string selectedFactionId)
				AssignPlayerFaction(playerId, selectedFactionId);
		};
		factionCell.Add(factionDropdown);

		var kindLabel = new Label
		{
			Text = player.Kind == RoomPlayerKind.Ai ? Localize("room-kind-ai") : Localize("room-kind-human"),
			TextSize = 16,
			TextColor = player.Kind == RoomPlayerKind.Ai ? _mutedText : ColorF.White,
			TextAlignment = TextAlignment.Center,
		};
		kindLabel.SetAnchors(new Vector2(0.54f, 0f), new Vector2(0.63f, 1f));
		kindLabel.SetOffsets(new Vector2(4f, 0f), new Vector2(-4f, 0f));

		var teamCell = new UiElement();
		teamCell.SetAnchors(new Vector2(0.63f, 0f), new Vector2(0.84f, 1f));
		teamCell.SetOffsets(new Vector2(4f, 0f), new Vector2(-4f, 0f));

		var canEditTeam = isAdmin && isLobby && !_teamsLocked;
		var prevTeamButton = theme is null ? new TextureButton() : new TextureButton(theme);
		prevTeamButton.Text.Text = "<";
		prevTeamButton.Text.TextSize = 16;
		prevTeamButton.Text.TextColor = ColorF.White;
		prevTeamButton.Enabled = canEditTeam && player.Team > 0;
		prevTeamButton.SetAligned(HorizontalAlignment.Left, VerticalAlignment.Center, new Vector2(32f, 32f));
		var currentTeam = player.Team;
		prevTeamButton.Clicked += _ => AssignPlayerTeam(playerId, Math.Max(0, currentTeam - 1));

		var teamLabel = new Label
		{
			Text = player.Team >= 0
				? Localize("room-team-label", ("team", player.Team + 1))
				: Localize("room-team-unassigned"),
			TextSize = 16,
			TextColor = ColorF.White,
			TextAlignment = TextAlignment.Center,
		};
		teamLabel.SetAnchors(Vector2.Zero, Vector2.One);
		teamLabel.SetOffsets(new Vector2(34f, 0f), new Vector2(-34f, 0f));

		var nextTeamButton = theme is null ? new TextureButton() : new TextureButton(theme);
		nextTeamButton.Text.Text = ">";
		nextTeamButton.Text.TextSize = 16;
		nextTeamButton.Text.TextColor = ColorF.White;
		nextTeamButton.Enabled = canEditTeam && player.Team < maxTeamIndex;
		nextTeamButton.SetAligned(HorizontalAlignment.Right, VerticalAlignment.Center, new Vector2(32f, 32f));
		nextTeamButton.Clicked += _ => AssignPlayerTeam(playerId, Math.Min(maxTeamIndex, Math.Max(0, currentTeam + 1)));

		teamCell.Add(prevTeamButton, teamLabel, nextTeamButton);

		var roleCell = new UiElement();
		roleCell.SetAnchors(new Vector2(0.84f, 0f), new Vector2(1f, 1f));
		roleCell.SetOffsets(new Vector2(4f, 0f), new Vector2(-12f, 0f));

		var colorSwatch = new ColorRect(ColorF.GetFactionColor(player.Id)) { Layer = 1 };
		colorSwatch.SetAligned(HorizontalAlignment.Left, VerticalAlignment.Center, new Vector2(18f, 18f), new Vector2(6f, 0f));

		var roleLabel = new Label
		{
			Text = isHost
				? Localize("room-role-host")
				: player.Kind == RoomPlayerKind.Ai
					? Localize("room-role-ai")
					: Localize("room-role-player"),
			TextSize = 16,
			TextColor = isHost ? _cyanAccent : _mutedText,
			TextAlignment = TextAlignment.Center,
		};
		roleLabel.SetAnchors(Vector2.Zero, Vector2.One);
		roleLabel.SetOffsets(new Vector2(28f, 0f), Vector2.Zero);

		roleCell.Add(colorSwatch, roleLabel);

		row.Add(nameLabel, factionCell, kindLabel, teamCell, roleCell);
		return row;
	}

	private void OnBackOrLeave()
	{
		if (Context?.Scenes.Scenes.Count > 1)
			Context.Scenes.Pop();
		else
			Context?.Scenes.Replace(new MainMenu(_client));
	}

	private void OnAddAi()
	{
		if (!_session.IsAdministrator || _session.Client.Room.State != BattleRoomState.Lobby) return;

		var room = _session.Client.Room;
		if (room.Count >= room.Options.MaxPlayers)
		{
			SetStatus(Localize("room-status-room-full", ("max", room.Options.MaxPlayers)), isError: true);
			RefreshUi();
			return;
		}

		try
		{
			var index = _nextAiIndex;
			while (room.Players.Any(p => string.Equals(p.Name, $"AI-{index}", StringComparison.Ordinal)))
				index++;
			_nextAiIndex = index + 1;

			var name = $"AI-{index}";
			if (_autoBalance) _pendingAutoBalanceAi.Add(name);
			_session.AddAi(name);
			SetStatus(Localize("room-status-ai-added", ("name", name)));
			RefreshUi();
		}
		catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
		{
			SetStatus(Localize("room-status-error", ("message", exception.Message)), isError: true);
			RefreshUi();
		}
	}

	private void OnShuffleTeams()
	{
		var room = _session.Client.Room;
		if (!_session.IsAdministrator || _teamsLocked || room.State != BattleRoomState.Lobby || room.Count <= 1) return;

		try
		{
			var shuffled = room.Players.OrderBy(_ => Random.Shared.Next()).ToList();
			for (var i = 0; i < shuffled.Count; i++)
				_session.AssignTeam(shuffled[i].Id, i % 2);

			SetStatus(Localize("room-status-teams-shuffled"));
			RefreshUi();
		}
		catch (Exception exception) when (exception is InvalidOperationException or ArgumentOutOfRangeException)
		{
			SetStatus(Localize("room-status-error", ("message", exception.Message)), isError: true);
			RefreshUi();
		}
	}

	private void AssignPlayerTeam(int playerId, int team)
	{
		if (!_session.IsAdministrator || _teamsLocked || _session.Client.Room.State != BattleRoomState.Lobby) return;

		try
		{
			_session.AssignTeam(playerId, team);
		}
		catch (Exception exception) when (exception is InvalidOperationException or ArgumentOutOfRangeException)
		{
			SetStatus(Localize("room-status-error", ("message", exception.Message)), isError: true);
			RefreshUi();
		}
	}

	private void AssignPlayerFaction(int playerId, string? factionId)
	{
		if (_session.Client.Room.State != BattleRoomState.Lobby) return;
		if (_session.Client.PlayerId != playerId && !_session.IsAdministrator) return;

		try
		{
			_session.AssignFaction(playerId, factionId);
		}
		catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
		{
			SetStatus(Localize("room-status-error", ("message", exception.Message)), isError: true);
			RefreshUi();
		}
	}

	private string ResolveFactionDisplayName(FactionDef faction)
		=> Localize($"{faction.LocalizationKey}-name");

	private void OnPrevMap()
	{
		if (_mapPaths.Count <= 1) return;
		_selectedMapIndex = (_selectedMapIndex - 1 + _mapPaths.Count) % _mapPaths.Count;
		LoadSelectedMap();
		RefreshUi();
	}

	private void OnNextMap()
	{
		if (_mapPaths.Count <= 1) return;
		_selectedMapIndex = (_selectedMapIndex + 1) % _mapPaths.Count;
		LoadSelectedMap();
		RefreshUi();
	}

	private void OnStart()
	{
		if (!_session.IsHost || !_session.IsAdministrator || _selectedMap is not { } map) return;
		if (_session.Client.Room.State != BattleRoomState.Lobby) return;

		try
		{
			_session.StartMatch(map, rules: new MatchRules(
				FogOfWarEnabled: _fogOfWarEnabled,
				SandboxMode: _sandboxMode && _sessionContext.Type == SessionType.Single));
			SetStatus(Localize("room-status-loading"));
			_started = true;
			Context?.Scenes.ReplaceAll(new GameScene(_client, _session));
		}
		catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
		{
			SetStatus(Localize("room-status-error", ("message", exception.Message)), isError: true);
			RefreshUi();
		}
	}

	private void OnToggleLockTeams(bool isChecked)
	{
		_teamsLocked = isChecked;
		RefreshUi();
	}

	private void OnToggleAutoBalance(bool isChecked)
	{
		_autoBalance = isChecked;
		if (!isChecked) _pendingAutoBalanceAi.Clear();
	}

	private void OnToggleFogOfWar(bool isChecked)
	{
		_fogOfWarEnabled = isChecked;
		RefreshUi();
	}

	private void OnToggleSandboxMode(bool isChecked)
	{
		if (_sessionContext.Type != SessionType.Single)
		{
			_sandboxMode = false;
			_sandboxModeSwitch?.SetCheckedSilent(false);
			return;
		}

		_sandboxMode = isChecked;
		_fogOfWarEnabled = !isChecked;
		_fogOfWarSwitch?.SetCheckedSilent(_fogOfWarEnabled);
		RefreshUi();
	}

	private void ProcessPendingAutoBalance()
	{
		if (_pendingAutoBalanceAi.Count == 0 || !_autoBalance || !_session.IsAdministrator) return;

		var room = _session.Client.Room;
		if (room.State != BattleRoomState.Lobby) return;

		foreach (var player in room.Players)
		{
			if (!_pendingAutoBalanceAi.Remove(player.Name)) continue;

			var team0 = room.Players.Count(p => p.Id != player.Id && p.Team == 0);
			var team1 = room.Players.Count(p => p.Id != player.Id && p.Team == 1);
			var targetTeam = team0 <= team1 ? 0 : 1;
			if (player.Team != targetTeam)
				AssignPlayerTeam(player.Id, targetTeam);
		}
	}

	private void DiscoverMaps()
	{
		_mapPaths.Clear();

		var fileSystem = _client.RequiredSession.Files.Root;
		if (fileSystem.DirectoryExists("/assets"))
		{
			foreach (var file in fileSystem.EnumerateFiles("/assets", "*.json", SearchOption.AllDirectories))
			{
				if (file.FullName.Contains("/Map/Skirmish/", StringComparison.OrdinalIgnoreCase))
					_mapPaths.Add(file);
			}
		}

		_mapPaths.Sort(static (left, right) => string.CompareOrdinal(left.FullName, right.FullName));

		if (_mapPaths.Count == 0 && fileSystem.FileExists(TestMapScene.MapPath))
			_mapPaths.Add(new UPath(TestMapScene.MapPath));

		_selectedMapIndex = 0;
	}

	private void LoadSelectedMap()
	{
		_selectedMap = null;
		_mapPreview?.ClearPreview();

		if (_mapPaths.Count == 0)
		{
			ApplySelectedMapUi();
			return;
		}

		var path = _mapPaths[_selectedMapIndex];
		try
		{
			var map = _client.RequiredSession.Assets.Load<Map>(path);
			_selectedMap = map;

			var extension = path.GetExtensionWithDot();
			var withoutExt = string.IsNullOrEmpty(extension)
				? path
				: new UPath(path.FullName[..^extension.Length]);
			var previewKey = TextureData.NormalizeKey(TextureData.MakeKey(withoutExt, "main"));
			if (_client.Assets.TryGet<TextureData>(previewKey, out var previewData))
			{
				_mapPreview?.SetPreview(previewKey, previewData.Size.X / MathF.Max(1f, previewData.Size.Y));
			}
			else
			{
				_mapPreview?.ClearPreview();
			}
		}
		catch (Exception exception)
		{
			SetStatus(Localize("room-status-error", ("message", exception.Message)), isError: true);
		}

		ApplySelectedMapUi();
	}

	private void ApplySelectedMapUi()
	{
		if (_mapPaths.Count == 0)
		{
			if (_mapNameLabel is not null) _mapNameLabel.Text = Localize("room-map-empty");
			if (_mapMetaLabel is not null) _mapMetaLabel.Text = string.Empty;
			return;
		}

		var path = _mapPaths[_selectedMapIndex];
		var mapId = path.GetNameWithoutExtension() ?? path.GetName();
		if (_mapNameLabel is not null) _mapNameLabel.Text = mapId;

		if (_mapMetaLabel is not null)
		{
			if (_selectedMap is { } map)
			{
				_mapMetaLabel.Text = Localize("room-map-meta",
					("width", map.Width),
					("height", map.Height),
					("id", mapId));
			}
			else
			{
				_mapMetaLabel.Text = mapId;
			}
		}
	}

	private string BuildUiStateKey()
	{
		var room = _session.Client.Room;
		var checksum = _session.Server?.Room.ModChecksum ?? room.ModChecksum;
		var playersKey = string.Join('|',
			room.Players.Select(p => $"{p.Id}:{p.Name}:{p.Team}:{(int)p.Kind}:{p.FactionId}"));
		return $"{room.State}:{room.AdministratorId}:{checksum}:{_session.IsHost}:{_session.IsAdministrator}:{_teamsLocked}:{_fogOfWarEnabled}:{_sandboxMode}:{_selectedMapIndex}:{_statusMessage}:{playersKey}";
	}

	private void SetStatus(string message, bool isError = false)
	{
		_statusMessage = message;
		_statusColor = isError ? _errorText : _statusText;
	}

	private string Localize(string id, params (string Name, object? Value)[] arguments)
	{
		var loc = _client.Session?.Content.Localization ?? LocalizationStore.DefaultFallback;
		return arguments.Length == 0 ? loc.GetMessage(id) : loc.GetMessage(id, arguments);
	}
}
