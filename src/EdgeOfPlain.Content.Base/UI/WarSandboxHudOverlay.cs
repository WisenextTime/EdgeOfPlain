using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using EdgeOfPlain.Client.Api.Rendering;
using EdgeOfPlain.Client.Api.UI;
using EdgeOfPlain.Client.Api.UI.Hud;
using EdgeOfPlain.Client.Api.UI.Layouts;
using EdgeOfPlain.Client.Api.UI.Widgets;
using EdgeOfPlain.Client.Api.UI.Widgets.Buttons;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.UI;

public sealed class WarSandboxHudOverlay : IGameHudOverlay
{
	private readonly record struct OwnerOption(int PlayerId, int Team, string Label);

	private Panel? _panel;
	private Dropdown? _unitDropdown;
	private Dropdown? _ownerDropdown;
	private TextureButton? _placeButton;
	private TextureButton? _deleteButton;
	private Switch? _fogSwitch;
	private bool _placing;
	private string _placeIdleText = "Place Unit";
	private string _placeActiveText = "Placing...";

	public bool IsPlacing => _placing;

	public bool IsActive(GameHudContext context) => context.Match.IsSandboxMode;

	public void Build(GameHudContext context, UiElement container)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(container);

		var theme = context.Theme;
		var loc = context.Content.Localization;
		_placeIdleText = Localize(loc, "sandbox-place-unit");
		_placeActiveText = Localize(loc, "sandbox-placing");

		var panel = theme is null ? new Panel() : new Panel(theme);
		panel.Name = "warSandboxPanel";
		panel.SetAnchored(Vector2.Zero, new Vector2(16f, 16f), new Vector2(268f, 224f));
		panel.PointerBlockMode = PointerBlockMode.Consume;
		_panel = panel;

		var stack = new LinearLayout
		{
			Name = "warSandboxLayout",
			Direction = LayoutDirection.Vertical,
			Spacing = 6f,
			CrossAxisAlignment = CrossAxisAlignment.Stretch,
		};
		stack.SetStretch(new Vector2(12f, 10f));

		var title = new Label
		{
			Name = "warSandboxTitle",
			Text = Localize(loc, "sandbox-title"),
			TextSize = 18,
			TextColor = new ColorF(60, 211, 255, 255),
			TextAlignment = TextAlignment.Left,
		};
		title.SetSize(new Vector2(240f, 24f));
		stack.Add(title);

		var unitDropdown = theme is null ? new Dropdown() : new Dropdown(theme);
		unitDropdown.Name = "sandboxUnitDropdown";
		unitDropdown.TextSize = 14;
		unitDropdown.ItemHeight = 28f;
		unitDropdown.MaxVisibleItems = 8;
		unitDropdown.SetSize(new Vector2(240f, 30f));

		var units = context.Content.Store.All<EntityDef>()
			.OrderBy(static d => d.Id, StringComparer.Ordinal)
			.ToArray();
		foreach (var unit in units)
			unitDropdown.AddItem(unit.Id, unit);
		if (units.Length > 0)
			unitDropdown.SelectedIndex = 0;
		_unitDropdown = unitDropdown;
		stack.Add(unitDropdown);

		var ownerDropdown = theme is null ? new Dropdown() : new Dropdown(theme);
		ownerDropdown.Name = "sandboxOwnerDropdown";
		ownerDropdown.TextSize = 14;
		ownerDropdown.ItemHeight = 28f;
		ownerDropdown.SetSize(new Vector2(240f, 30f));

		var owners = BuildOwnerOptions(context, loc);
		foreach (var option in owners)
			ownerDropdown.AddItem(option.Label, option);
		if (owners.Count > 0)
			ownerDropdown.SelectedIndex = 0;
		_ownerDropdown = ownerDropdown;
		stack.Add(ownerDropdown);

		var buttonsRow = new LinearLayout
		{
			Name = "sandboxActionsRow",
			Direction = LayoutDirection.Horizontal,
			Spacing = 8f,
			CrossAxisAlignment = CrossAxisAlignment.Center,
		};
		buttonsRow.SetSize(new Vector2(240f, 36f));

		var placeButton = theme is null ? new TextureButton() : new TextureButton(theme);
		placeButton.Name = "sandboxPlaceButton";
		placeButton.Text.Text = _placeIdleText;
		placeButton.Text.TextSize = 14;
		placeButton.Text.TextColor = ColorF.White;
		placeButton.SetSize(new Vector2(116f, 34f));
		placeButton.Clicked += _ => SetPlacing(!_placing);
		_placeButton = placeButton;

		var deleteButton = theme is null ? new TextureButton() : new TextureButton(theme);
		deleteButton.Name = "sandboxDeleteButton";
		deleteButton.Text.Text = Localize(loc, "sandbox-delete-selected");
		deleteButton.Text.TextSize = 14;
		deleteButton.Text.TextColor = ColorF.White;
		deleteButton.SetSize(new Vector2(116f, 34f));
		deleteButton.Clicked += _ => DeleteSelected(context);
		_deleteButton = deleteButton;

		buttonsRow.Add(placeButton, deleteButton);
		stack.Add(buttonsRow);

		var fogRow = new UiElement { Name = "sandboxFogRow" };
		fogRow.SetSize(new Vector2(240f, 30f));

		var fogLabel = new Label
		{
			Text = Localize(loc, "sandbox-fog-toggle"),
			TextSize = 15,
			TextColor = ColorF.White,
			TextAlignment = TextAlignment.Left,
		};
		fogLabel.SetAnchors(Vector2.Zero, new Vector2(0.7f, 1f));

		var fogSwitch = theme is null ? new Switch() : new Switch(theme);
		fogSwitch.Name = "sandboxFogSwitch";
		fogSwitch.SetAligned(HorizontalAlignment.Right, VerticalAlignment.Center, fogSwitch.Size);
		fogSwitch.SetCheckedSilent(context.Match.FogOfWarEnabled);
		fogSwitch.CheckedChanged += (_, enabled) =>
		{
			if (context.World is not { } world) return;
			context.SubmitCommand(new SetFogOfWarCommand(enabled)
			{
				WorldKey = world.Key,
				PlayerId = context.LocalPlayerId ?? 0,
			});
		};
		_fogSwitch = fogSwitch;

		fogRow.Add(fogLabel, fogSwitch);
		stack.Add(fogRow);

		panel.Add(stack);
		container.Add(panel);
	}

	public void Update(GameHudContext context, LogicTime time)
	{
		if (_fogSwitch is not null)
		{
			var enabled = context.Match.FogOfWarEnabled;
			if (_fogSwitch.IsChecked != enabled)
				_fogSwitch.SetCheckedSilent(enabled);
		}

		if (_deleteButton is not null)
			_deleteButton.Enabled = context.SelectedUnits.Count > 0;
	}

	public bool HandleInput(GameHudContext context, IInputState input)
	{
		if (!_placing) return false;

		if (input.WasKeyPressed(Key.Escape) || input.WasMouseButtonPressed(MouseButton.Right))
		{
			SetPlacing(false);
			return true;
		}

		if (!input.WasMouseButtonPressed(MouseButton.Left))
			return false;

		if (_panel is not null && _panel.Contains(input.MousePosition))
			return false;

		if (context.World is not { } world) return false;
		if (_unitDropdown?.SelectedValue is not EntityDef def) return false;
		if (_ownerDropdown?.SelectedValue is not OwnerOption ownerOption) return false;

		var size = context.Client.Window.Size;
		var viewport = new Vector2(size.Width, size.Height);
		var worldPos = viewport is { X: > 0f, Y: > 0f }
			? context.Client.WorldCamera.Current.ScreenToWorld(input.MousePosition, viewport)
			: context.Client.WorldCamera.Current.Position;

		var pos = new Vector2d((Fixed64)worldPos.X, (Fixed64)worldPos.Y);
		var transform = new TransformComponent
		{
			Position = pos,
			PreviousPosition = pos,
		};

		context.SubmitCommand(new SpawnEntityCommand(def, transform)
		{
			WorldKey = world.Key,
			PlayerId = context.LocalPlayerId ?? 0,
			OwnerPlayerId = ownerOption.PlayerId,
			Team = ownerOption.Team,
		});
		return true;
	}

	public void OnWorldSynchronized(GameHudContext context)
	{
		SetPlacing(false);
		_fogSwitch?.SetCheckedSilent(context.Match.FogOfWarEnabled);
	}

	public void Dispose()
	{
		_panel = null;
		_unitDropdown = null;
		_ownerDropdown = null;
		_placeButton = null;
		_deleteButton = null;
		_fogSwitch = null;
		_placing = false;
	}

	private void SetPlacing(bool placing)
	{
		_placing = placing;
		if (_placeButton is not null)
			_placeButton.Text.Text = placing ? _placeActiveText : _placeIdleText;
	}

	private static void DeleteSelected(GameHudContext context)
	{
		if (context.World is not { } world || context.SelectedUnits.Count == 0) return;

		var playerId = context.LocalPlayerId ?? 0;
		for (var i = 0; i < context.SelectedUnits.Count; i++)
		{
			context.SubmitCommand(new DeleteEntityCommand(context.SelectedUnits[i])
			{
				WorldKey = world.Key,
				PlayerId = playerId,
			});
		}
	}

	private static List<OwnerOption> BuildOwnerOptions(GameHudContext context, LocalizationStore loc)
	{
		var localPlayerId = context.LocalPlayerId ?? 0;
		var localTeam = context.LocalTeam ?? 0;

		var enemyPlayer = context.Players.FirstOrDefault(p =>
			p.Id != localPlayerId && p.Id >= 0 && p.Team != PlayerTable.Neutral && p.Team != localTeam);

		var enemyId = enemyPlayer.Id != 0 || context.Players.Any(p => p.Id == 0 && p.Id != localPlayerId && p.Team != localTeam)
			? enemyPlayer.Id
			: (localPlayerId == 1 ? 2 : 1);
		var enemyTeam = context.Players.Any(p => p.Id == enemyId && p.Team >= 0 && p.Team != localTeam)
			? enemyPlayer.Team
			: (localTeam == 1 ? 0 : 1);

		return
		[
			new OwnerOption(localPlayerId, localTeam, Localize(loc, "sandbox-owner-ally")),
			new OwnerOption(enemyId, enemyTeam, Localize(loc, "sandbox-owner-enemy")),
			new OwnerOption(-1, PlayerTable.Neutral, Localize(loc, "sandbox-owner-neutral")),
		];
	}

	private static string Localize(LocalizationStore loc, string key)
		=> loc.GetMessage(key);
}
